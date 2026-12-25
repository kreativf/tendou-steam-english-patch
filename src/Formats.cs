// Shared by the setup and the build tool: how the files are opened before they are compared, and how a .delta is applied.
//   raw   the file as it is
//   scen  scenario/tutorial file: header (0x25F bytes) + Koei "CWL" compression  -> header + unpacked data; packed again after patching
//   pdf   the manual: the file + its streams, decrypted with the empty password every PDF reader uses + the unpacked object streams (never packed again)
using System; using System.Collections.Generic; using System.IO; using System.IO.Compression; using System.Linq; using System.Security.Cryptography; using System.Text;
static class Formats {
    public const int HEAD = 0x25F;
    public static byte[] Open(string kind, byte[] f) { return kind == "scen" ? Scen(f) : kind == "pdf" ? Pdf(f) : f; }
    public static byte[] Close(string kind, byte[] d) { return kind == "scen" ? ScenPack(d) : d; }

    public static byte[] Apply(byte[] a, byte[] d, int size) {
        var o = new byte[size]; int p = 0, q = 0; long last = 0;
        while (q < size) { int n = (int)V(d, ref p); Buffer.BlockCopy(d, p, o, q, n); p += n; q += n; int m = (int)V(d, ref p); ulong z = V(d, ref p); long s = last + ((long)(z >> 1) ^ -(long)(z & 1)); if (m > 0) Buffer.BlockCopy(a, checked((int)s), o, q, m); q += m; last = s + m; }
        return o;
    }
    static ulong V(byte[] d, ref int p) { ulong v = 0; int s = 0; byte b; do { b = d[p++]; v |= (ulong)(b & 127) << s; s += 7; } while (b > 127); return v; }

    // ---- CWL: 'CWL' 1A, unpacked size, packed size, table of the 256 bytes by frequency, then bits. Code of a value: n-1 ones, a zero, n bits of value-(2^n-2).
    static byte[] Scen(byte[] f) {
        int size = BitConverter.ToInt32(f, HEAD + 4), t = HEAD + 12, q = HEAD; long pos = (long)(HEAD + 0x10C) * 8; if (BitConverter.ToUInt32(f, HEAD) != 0x1A43574C) throw new InvalidDataException("CWL");
        var o = new byte[HEAD + size]; Buffer.BlockCopy(f, 0, o, 0, HEAD);
        Func<int> bit = () => { int b = f[pos >> 3] >> (7 - (int)(pos & 7)) & 1; pos++; return b; };
        Func<int> val = () => { int n = 1; while (bit() == 1) n++; int v = 0; for (int i = 0; i < n; i++) v = v << 1 | bit(); return (1 << n) - 2 + v; };
        while (q < o.Length) { int s = val(); if (s < 256) o[q++] = f[t + s]; else { int dist = s - 256, n = val() + 3; for (; n > 0 && q < o.Length; n--, q++) o[q] = o[q - dist]; } }
        return o;
    }
    static byte[] ScenPack(byte[] d) {
        int N = d.Length - HEAD; var x = new byte[N]; Buffer.BlockCopy(d, HEAD, x, 0, N);
        var cnt = new int[256]; var first = new int[256]; for (int k = 0; k < 256; k++) first[k] = int.MaxValue; for (int k = 0; k < N; k++) if (cnt[x[k]]++ == 0) first[x[k]] = k;
        var order = Enumerable.Range(0, 256).OrderByDescending(b => cnt[b]).ThenBy(b => first[b]).ThenBy(b => b).ToArray(); var rank = new int[256]; for (int k = 0; k < 256; k++) rank[order[k]] = k;
        var o = new MemoryStream(); int acc = 0, na = 0; Action<int, int> bits = (v, n) => { while (n-- > 0) { acc = acc << 1 | (v >> n & 1); if (++na == 8) { o.WriteByte((byte)acc); acc = 0; na = 0; } } };
        Func<int, int> len = v => { int n = 1; while (v >= (1 << (n + 1)) - 2) n++; return n; }; Action<int> put = v => { int n = len(v); bits(((1 << (n - 1)) - 1) << 1, n); bits(v - ((1 << n) - 2), n); };
        var head = new int[1 << 24]; var prev = new int[N]; Action<int> ins = p => { if (p + 3 <= N) { int k = x[p] << 16 | x[p + 1] << 8 | x[p + 2]; prev[p] = head[k]; head[k] = p + 1; } };
        int i = 0;
        while (i < N) {
            int bl = 0, bd = 0;
            if (i + 3 <= N) { int c = head[x[i] << 16 | x[i + 1] << 8 | x[i + 2]] - 1; for (int tries = 0; c >= 0 && tries < 32; tries++) { int l = 3; while (i + l < N && x[c + l] == x[i + l]) l++; if (l > bl) { bl = l; bd = i - c; } c = prev[c] - 1; } }
            if (bl >= 3 && 2 * len(256 + bd) + 2 * len(bl - 3) < 9 * bl) {
                put(256 + bd); put(bl - 3); int end = i + bl;
                if (bl < 256) for (int p = i; p < end; p++) ins(p); else { for (int p = i; p < i + 8; p++) ins(p); for (int p = end - 8; p < end; p++) ins(p); }
                i = end;
            } else { put(rank[x[i]]); ins(i); i++; }
        }
        if (na > 0) o.WriteByte((byte)(acc << (8 - na)));
        var r = new MemoryStream(); r.Write(d, 0, HEAD); r.Write(BitConverter.GetBytes(0x1A43574C), 0, 4); r.Write(BitConverter.GetBytes(N), 0, 4); r.Write(BitConverter.GetBytes((int)o.Length), 0, 4); foreach (var b in order) r.WriteByte((byte)b); o.WriteTo(r); return r.ToArray();
    }

    // ---- PDF 1.6, standard security handler V4/R4 (AES-128), empty user password
    static int Find(byte[] f, string s, int from, int to) { for (int i = from; i <= to - s.Length; i++) { int k = 0; while (k < s.Length && f[i + k] == s[k]) k++; if (k == s.Length) return i; } return -1; }
    static int Num(byte[] f, int p) { while (f[p] == ' ') p++; int v = 0; while (f[p] >= '0' && f[p] <= '9') v = v * 10 + f[p++] - '0'; return v; }
    static byte[] Key(byte[] f) {
        int e = Find(f, "/CFM/AESV2", 0, f.Length), o = Find(f, "/O(", e, f.Length) + 3, id = Find(f, "/ID[<", 0, f.Length) + 5; var m = new MemoryStream();
        m.Write(new byte[] { 0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08, 0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A }, 0, 32);
        for (int n = 0; n < 32; n++) { if (f[o] == '\\') { o++; byte c = f[o]; m.WriteByte(c == 'n' ? (byte)10 : c == 'r' ? (byte)13 : c == 't' ? (byte)9 : c == 'b' ? (byte)8 : c == 'f' ? (byte)12 : c); } else m.WriteByte(f[o]); o++; }
        m.Write(BitConverter.GetBytes(-Num(f, Find(f, "/P -", e, f.Length) + 4)), 0, 4); for (int n = 0; n < 16; n++) m.WriteByte(Convert.ToByte(Encoding.ASCII.GetString(f, id + 2 * n, 2), 16));
        using (var h = MD5.Create()) { var k = h.ComputeHash(m.ToArray()); for (int n = 0; n < 50; n++) k = h.ComputeHash(k); return k; }
    }
    static byte[] Pdf(byte[] f) {
        var key = Key(f); var o = new MemoryStream(); o.Write(f, 0, f.Length); int p = 0;
        using (var h = MD5.Create()) using (var aes = Aes.Create()) { aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
            while ((p = Find(f, " obj", p, f.Length)) >= 0) {
                int body = p + 4, q = p - 1; p = body; while (q > 0 && f[q] >= '0' && f[q] <= '9') q--; if (f[q] != ' ') continue; int gen = Num(f, q); q--; while (q > 0 && f[q] >= '0' && f[q] <= '9') q--; int num = Num(f, q + 1);
                int s = Find(f, "stream", body, Math.Min(f.Length, body + 4000)), e = Find(f, "endobj", body, Math.Min(f.Length, body + 4000)); if (s < 0 || (e >= 0 && e < s)) continue;
                int l = Find(f, "/Length ", body, s); if (l < 0) continue; int n = Num(f, l + 8), d = s + 6; if (f[d] == 13) d++; if (f[d] == 10) d++; if (d + n > f.Length || Find(f, "endstream", d + n, Math.Min(f.Length, d + n + 12)) < 0) continue; p = d + n;
                if (Find(f, "/XRef", body, s) >= 0 || n < 32 || n % 16 != 0) continue;
                var k = new byte[25]; Buffer.BlockCopy(key, 0, k, 0, 16); k[16] = (byte)num; k[17] = (byte)(num >> 8); k[18] = (byte)(num >> 16); k[19] = (byte)gen; k[20] = (byte)(gen >> 8); k[21] = 0x73; k[22] = 0x41; k[23] = 0x6C; k[24] = 0x54;
                var iv = new byte[16]; Buffer.BlockCopy(f, d, iv, 0, 16); byte[] c; try { using (var t = aes.CreateDecryptor(h.ComputeHash(k), iv)) c = t.TransformFinalBlock(f, d + 16, n - 16); } catch (CryptographicException) { continue; }
                o.Write(c, 0, c.Length);
                if (Find(f, "/ObjStm", body, s) >= 0) using (var z = new DeflateStream(new MemoryStream(c, 2, c.Length - 2), CompressionMode.Decompress)) z.CopyTo(o);
            } }
        return o.ToArray();
    }
}
