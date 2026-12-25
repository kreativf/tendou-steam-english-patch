// MakeDelta list.txt  (each line: kind TAB original TAB new TAB output)  - writes only the differences between two files.
// Format of a .delta: repeated [varint n][n new bytes][varint m][zigzag varint: offset in the original minus the end of the last copy][copy m bytes], until the new file is complete.
using System; using System.IO; using System.Threading.Tasks;
static class MakeDelta {
    const int K = 12; const int BITS = 24;
    static int H(byte[] a, int i) { ulong x = BitConverter.ToUInt64(a, i); uint y = BitConverter.ToUInt32(a, i + 8); return (int)(((x * 0x9E3779B97F4A7C15UL) ^ (y * 0xC2B2AE3D27D4EB4FUL)) * 0xFF51AFD7ED558CCDUL >> (64 - BITS)); }
    static void V(Stream o, ulong v) { while (v > 127) { o.WriteByte((byte)(v | 128)); v >>= 7; } o.WriteByte((byte)v); }
    static int Len(byte[] a, int i, byte[] b, int j) { int n = 0; while (i + n < a.Length && j + n < b.Length && a[i + n] == b[j + n]) n++; return n; }
    static string Make(string kind, string fa, string fb, string fo) {
        var a = Formats.Open(kind, File.ReadAllBytes(fa)); var full = File.ReadAllBytes(fb); var b = kind == "scen" ? Formats.Open(kind, full) : full; var T = new int[1 << BITS]; for (int i = a.Length - K; i >= 0; i--) T[H(a, i)] = i + 1;
        long lit = 0; int j = 0, start = 0, last = 0; Directory.CreateDirectory(Path.GetDirectoryName(fo));
        using (var o = new MemoryStream()) {
            while (j < b.Length) {
                int bi = -1, bn = 0, c = last + (j - start);                  // same place as before, shifted by what was replaced
                if (c < a.Length) { int n = Len(a, c, b, j); if (n >= (j == start ? 4 : 6)) { bi = c; bn = n; } }
                if (bn < 64 && j + K <= b.Length) { int t = T[H(b, j)] - 1; if (t >= 0) { int n = Len(a, t, b, j); if (n >= K && n > bn + 8) { bi = t; bn = n; } } }
                if (bi < 0) { j++; continue; }
                while (bi > 0 && j > start && a[bi - 1] == b[j - 1]) { bi--; j--; bn++; }
                V(o, (ulong)(j - start)); o.Write(b, start, j - start); lit += j - start; V(o, (ulong)bn); long d = (long)bi - last; V(o, (ulong)((d << 1) ^ (d >> 63)));
                j += bn; start = j; last = bi + bn;
            }
            if (start < b.Length) { V(o, (ulong)(b.Length - start)); o.Write(b, start, b.Length - start); lit += b.Length - start; V(o, 0); V(o, 0); }
            var r = Formats.Close(kind, Formats.Apply(a, o.ToArray(), b.Length)); if (!System.Linq.Enumerable.SequenceEqual(r, full)) throw new Exception("does not give the same file again: " + fb);
            File.WriteAllBytes(fo, o.ToArray());
        }
        return b.Length + "\t" + lit;
    }
    static int Main(string[] v) {
        var L = File.ReadAllLines(v[0]); var R = new string[L.Length];
        Parallel.For(0, L.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => { var c = L[i].Split('\t'); R[i] = Make(c[0], c[1], c[2], c[3]) + "\t" + c[3]; });
        foreach (var r in R) Console.WriteLine(r); return 0;
    }
}
