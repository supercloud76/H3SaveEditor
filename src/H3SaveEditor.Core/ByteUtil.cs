using System.Runtime.InteropServices;
using System.Text;

namespace H3SaveEditor.Core;

/// <summary>Byte-level helpers mirroring h3sed's util.bytoi/itoby/to_unicode.</summary>
public static class ByteUtil
{
    public static readonly Encoding Latin1 = Encoding.Latin1;

    private const uint FFFF = 0xFF;

    [DllImport("kernel32")] private static extern uint GetACP();

    private static Encoding? _acp;
    public static Encoding SystemAcp
    {
        get
        {
            if (_acp == null)
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                try { _acp = Encoding.GetEncoding((int)GetACP(), EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback); }
                catch { _acp = Encoding.UTF8; }
            }
            return _acp;
        }
    }

    public static uint Bytoi(byte[] blob, int offset = 0)
    {
        uint v = 0;
        for (int i = 0; i < blob.Length - offset; i++) v |= (uint)blob[offset + i] << (8 * i);
        return v;
    }

    public static uint Bytoi(Span<byte> blob)
    {
        uint v = 0;
        for (int i = 0; i < blob.Length; i++) v |= (uint)blob[i] << (8 * i);
        return v;
    }

    /// <summary>64-bit little-endian read for 8-byte IDs (spell scrolls); Bytoi's uint shifts wrap at 32 bits.</summary>
    public static long Bytoi64(byte[] blob, int offset = 0)
    {
        long v = 0;
        for (int i = 0; i < blob.Length - offset; i++) v |= (long)blob[offset + i] << (8 * i);
        return v;
    }

    public static byte[] ItoBytes(ulong value, int length)
    {
        var b = new byte[length];
        for (int i = 0; i < length; i++) b[i] = (byte)((value >> (8 * i)) & 0xFF);
        return b;
    }

    public static string ToLatin1(byte[] bytes, int offset, int length) => Latin1.GetString(bytes, offset, length);
    public static string ToLatin1(byte[] bytes) => Latin1.GetString(bytes);
    public static byte[] FromLatin1(string s) => Latin1.GetBytes(s);

    /// <summary>Decodes bytes like h3sed util.to_unicode: system locale codepage first, UTF-8 with replacement as fallback.</summary>
    public static string DecodeText(byte[] bytes, int offset, int length)
    {
        if (length <= 0) return "";
        try { return SystemAcp.GetString(bytes, offset, length); }
        catch (DecoderFallbackException) { }
        return Encoding.UTF8.GetString(Slice(bytes, offset, length));
    }

    public static string DecodeText(byte[] bytes) => DecodeText(bytes, 0, bytes.Length);

    public static byte[] Slice(byte[] bytes, int offset, int length)
    {
        var r = new byte[length];
        Array.Copy(bytes, offset, r, 0, length);
        return r;
    }

    public static byte[] Concat(byte[] a, byte[] b)
    {
        var r = new byte[a.Length + b.Length];
        Array.Copy(a, 0, r, 0, a.Length);
        Array.Copy(b, 0, r, a.Length, b.Length);
        return r;
    }

    public static bool AllEqual(byte[] blob, int offset, int length, byte value)
    {
        for (int i = 0; i < length; i++) if (blob[offset + i] != value) return false;
        return true;
    }
}

