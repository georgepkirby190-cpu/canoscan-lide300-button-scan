using System;
using System.IO;
using System.IO.Compression;

// Converts a (potentially multi-gigabyte) BMP to PNG row by row, so a 2400 dpi
// scan never has to fit in memory. Supports the formats ScanGear produces:
// 24/32-bit colour, 8-bit palette and 1-bit black & white.
static class BmpToPng
{
    class Header
    {
        public int Width, Height;
        public int BitsPerPixel;
        public int RowStride;
        public long PixelOffset;
        public bool BottomUp;
        public byte[] PaletteRgb;   // null when not palettised
        public int PaletteCount;
    }

    public static void Convert(string bmpPath, string pngPath)
    {
        Convert(bmpPath, pngPath, false);
    }

    public static void Convert(string bmpPath, string pngPath, bool rotate180)
    {
        Header h;
        using (FileStream bmp = new FileStream(bmpPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
        {
            h = ReadHeader(bmp);
        }

        string temp = pngPath + ".zlib";
        try
        {
            WriteZlibRows(bmpPath, temp, h, rotate180);
            WritePng(pngPath, temp, h);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    static Header ReadHeader(FileStream bmp)
    {
        byte[] fileHeader = new byte[14];
        ReadExact(bmp, fileHeader, 14);
        if (fileHeader[0] != (byte)'B' || fileHeader[1] != (byte)'M')
            throw new InvalidDataException("Not a BMP file.");

        long pixelOffset = BitConverter.ToUInt32(fileHeader, 10);

        byte[] info = new byte[40];
        ReadExact(bmp, info, 40);
        int infoSize = BitConverter.ToInt32(info, 0);
        int width = BitConverter.ToInt32(info, 4);
        int height = BitConverter.ToInt32(info, 8);
        short bpp = BitConverter.ToInt16(info, 14);
        int compression = BitConverter.ToInt32(info, 16);
        int coloursUsed = BitConverter.ToInt32(info, 32);

        if (compression != 0) throw new InvalidDataException("Compressed BMP is not supported.");
        if (bpp != 1 && bpp != 8 && bpp != 24 && bpp != 32)
            throw new InvalidDataException("Unsupported BMP depth: " + bpp);

        Header h = new Header();
        h.Width = width;
        h.BottomUp = height > 0;
        h.Height = Math.Abs(height);
        h.BitsPerPixel = bpp;
        h.PixelOffset = pixelOffset;
        h.RowStride = ((width * bpp + 31) / 32) * 4;

        if (bpp <= 8)
        {
            int count = coloursUsed != 0 ? coloursUsed : (1 << bpp);
            h.PaletteCount = count;
            h.PaletteRgb = new byte[count * 3];
            byte[] entry = new byte[4];
            bmp.Seek(14 + infoSize, SeekOrigin.Begin);
            for (int i = 0; i < count; i++)
            {
                ReadExact(bmp, entry, 4);
                h.PaletteRgb[i * 3 + 0] = entry[2];
                h.PaletteRgb[i * 3 + 1] = entry[1];
                h.PaletteRgb[i * 3 + 2] = entry[0];
            }
        }

        return h;
    }

    static void WriteZlibRows(string bmpPath, string tempPath, Header h, bool rotate180)
    {
        int outStride = OutStride(h);
        byte[] row = new byte[h.RowStride];
        byte[] outRow = new byte[outStride + 1];
        outRow[0] = 0; // PNG filter: none

        using (FileStream bmp = new FileStream(bmpPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
        using (FileStream zlib = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        {
            zlib.WriteByte(0x78); // zlib header, default compression
            zlib.WriteByte(0x9C);

            Adler32 adler = new Adler32();
            using (DeflateStream deflate = new DeflateStream(zlib, CompressionMode.Compress, true))
            {
                for (int y = 0; y < h.Height; y++)
                {
                    int sourceRow;
                    if (!rotate180) sourceRow = h.BottomUp ? (h.Height - 1 - y) : y;
                    else sourceRow = h.BottomUp ? y : (h.Height - 1 - y);
                    bmp.Seek(h.PixelOffset + (long)sourceRow * h.RowStride, SeekOrigin.Begin);
                    ReadExact(bmp, row, h.RowStride);
                    Transform(row, outRow, h, rotate180);
                    deflate.Write(outRow, 0, outRow.Length);
                    adler.Update(outRow, 0, outRow.Length);
                }
            }

            byte[] checksum = adler.GetBytes();
            zlib.Write(checksum, 0, 4);
        }
    }

    static int OutStride(Header h)
    {
        switch (h.BitsPerPixel)
        {
            case 24: return h.Width * 3;
            case 32: return h.Width * 4;
            case 8: return h.Width;
            default: return (h.Width + 7) / 8;
        }
    }

    static void Transform(byte[] source, byte[] target, Header h, bool reverse)
    {
        int width = h.Width;
        switch (h.BitsPerPixel)
        {
            case 24:
                for (int x = 0; x < width; x++)
                {
                    int sx = reverse ? (width - 1 - x) : x;
                    int s = sx * 3;
                    int t = 1 + x * 3;
                    target[t + 0] = source[s + 2];
                    target[t + 1] = source[s + 1];
                    target[t + 2] = source[s + 0];
                }
                break;
            case 32:
                for (int x = 0; x < width; x++)
                {
                    int sx = reverse ? (width - 1 - x) : x;
                    int s = sx * 4;
                    int t = 1 + x * 4;
                    target[t + 0] = source[s + 2];
                    target[t + 1] = source[s + 1];
                    target[t + 2] = source[s + 0];
                    target[t + 3] = source[s + 3] == 0 ? (byte)255 : source[s + 3];
                }
                break;
            case 8:
                if (!reverse)
                {
                    Buffer.BlockCopy(source, 0, target, 1, width);
                }
                else
                {
                    for (int x = 0; x < width; x++) target[1 + x] = source[width - 1 - x];
                }
                break;
            default:
                int bytes = (width + 7) / 8;
                Array.Clear(target, 1, bytes);
                for (int x = 0; x < width; x++)
                {
                    int sx = reverse ? (width - 1 - x) : x;
                    if ((source[sx >> 3] & (0x80 >> (sx & 7))) != 0)
                        target[1 + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                }
                break;
        }
    }

    static void WritePng(string pngPath, string zlibPath, Header h)
    {
        byte[] ihdr = new byte[13];
        WriteUInt32BE(ihdr, 0, (uint)h.Width);
        WriteUInt32BE(ihdr, 4, (uint)h.Height);
        ihdr[8] = (h.BitsPerPixel == 1) ? (byte)1 : (byte)8;
        ihdr[9] = (byte)(h.BitsPerPixel == 32 ? 6 : (h.BitsPerPixel == 24 ? 2 : (h.BitsPerPixel == 8 ? 3 : 0)));
        ihdr[10] = 0; // deflate
        ihdr[11] = 0; // adaptive filtering
        ihdr[12] = 0; // no interlace

        using (FileStream output = new FileStream(pngPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        {
            output.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
            WriteChunkHeader(output, "IHDR", ihdr.Length);
            output.Write(ihdr, 0, ihdr.Length);
            WriteUInt32BE(output, Adler32.Finish(Adler32.Crc(ihdr, 0, ihdr.Length, Adler32.CrcOf("IHDR"))));

            if (h.PaletteRgb != null)
            {
                WriteChunkHeader(output, "PLTE", h.PaletteRgb.Length);
                output.Write(h.PaletteRgb, 0, h.PaletteRgb.Length);
                WriteUInt32BE(output, Adler32.Finish(Adler32.Crc(h.PaletteRgb, 0, h.PaletteRgb.Length, Adler32.CrcOf("PLTE"))));
            }

            long length = new FileInfo(zlibPath).Length;
            WriteChunkHeader(output, "IDAT", (int)length);
            uint crc = Adler32.CrcOf("IDAT");
            byte[] buffer = new byte[1 << 20];
            using (FileStream zlib = File.OpenRead(zlibPath))
            {
                int read;
                while ((read = zlib.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    crc = Adler32.Crc(buffer, 0, read, crc);
                }
            }
            WriteUInt32BE(output, Adler32.Finish(crc));

            WriteChunkHeader(output, "IEND", 0);
            WriteUInt32BE(output, Adler32.Finish(Adler32.CrcOf("IEND")));
        }
    }

    static void WriteChunkHeader(Stream s, string type, int length)
    {
        WriteUInt32BE(s, (uint)length);
        byte[] t = new byte[] { (byte)type[0], (byte)type[1], (byte)type[2], (byte)type[3] };
        s.Write(t, 0, 4);
    }

    static void WriteUInt32BE(byte[] buffer, int offset, uint value)
    {
        buffer[offset + 0] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    static void WriteUInt32BE(Stream s, uint value)
    {
        byte[] b = new byte[4];
        WriteUInt32BE(b, 0, value);
        s.Write(b, 0, 4);
    }

    static void ReadExact(Stream s, byte[] buffer, int count)
    {
        int total = 0;
        while (total < count)
        {
            int read = s.Read(buffer, total, count - total);
            if (read <= 0) throw new EndOfStreamException();
            total += read;
        }
    }

    class Adler32
    {
        uint a = 1, b = 0;

        public void Update(byte[] data, int offset, int count)
        {
            for (int i = 0; i < count; i++)
            {
                a = (a + data[offset + i]) % 65521;
                b = (b + a) % 65521;
            }
        }

        public byte[] GetBytes()
        {
            uint value = (b << 16) | a;
            return new byte[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };
        }

        static uint[] table;

        static void InitTable()
        {
            table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++)
                    c = ((c & 1) != 0) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                table[i] = c;
            }
        }

        public static uint Crc(byte[] data, int offset, int count, uint seed)
        {
            if (table == null) InitTable();
            uint c = seed;
            for (int i = 0; i < count; i++)
                c = table[(c ^ data[offset + i]) & 0xFF] ^ (c >> 8);
            return c;
        }

        public static uint CrcOf(string type)
        {
            byte[] b = new byte[] { (byte)type[0], (byte)type[1], (byte)type[2], (byte)type[3] };
            return Crc(b, 0, 4, 0xFFFFFFFFu);
        }

        public static uint Finish(uint running)
        {
            return running ^ 0xFFFFFFFFu;
        }
    }
}
