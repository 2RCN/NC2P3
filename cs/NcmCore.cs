using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace NcmTool
{
    /// <summary>NCM 解密核心：AES-128-ECB 解密钥 + RC4 密钥流异或还原音频</summary>
    public static class NcmCore
    {
        static readonly byte[] CoreKey = Hex("687A4852416D736F356B496E62617857"); // b"hzHRAmso5kInbaxW"
        static readonly byte[] MetaKey = Hex("2331346C6A6B5F215C5D2630553C2728");
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("CTENFDAM");
        static readonly byte[] KeyPrefix = Encoding.ASCII.GetBytes("neteasecloudmusic");
        static readonly byte[] MetaPrefix = Encoding.ASCII.GetBytes("163 key(Don't modify):");

        public static byte[] Hex(string s)
        {
            byte[] b = new byte[s.Length / 2];
            for (int i = 0; i < b.Length; i++)
                b[i] = Convert.ToByte(s.Substring(i * 2, 2), 16);
            return b;
        }

        public static byte[] AesEcbDecrypt(byte[] data, byte[] key)
        {
            if (data == null || data.Length == 0 || data.Length % 16 != 0)
                throw new NcmException("AES 密文长度异常");
            using (var aes = new RijndaelManaged())
            {
                aes.Key = key;
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.None;
                using (var dec = aes.CreateDecryptor())
                {
                    byte[] plain = dec.TransformFinalBlock(data, 0, data.Length);
                    int pad = plain[plain.Length - 1];
                    if (pad >= 1 && pad <= 16)
                    {
                        bool ok = true;
                        for (int i = plain.Length - pad; i < plain.Length; i++)
                            if (plain[i] != pad) { ok = false; break; }
                        if (ok)
                        {
                            byte[] trimmed = new byte[plain.Length - pad];
                            Array.Copy(plain, trimmed, trimmed.Length);
                            return trimmed;
                        }
                    }
                    return plain;
                }
            }
        }

        static byte[] BuildKeyBox(byte[] key)
        {
            if (key == null || key.Length == 0) throw new NcmException("流密钥为空");
            byte[] box = new byte[256];
            for (int i = 0; i < 256; i++) box[i] = (byte)i;
            int last = 0, offset = 0;
            for (int i = 0; i < 256; i++)
            {
                byte swap = box[i];
                int c = key[offset] + swap + last;
                box[i] = box[c & 0xFF];
                box[c & 0xFF] = swap;
                last = c & 0xFF;
                offset = (offset + 1) % key.Length;
            }
            return box;
        }

        static byte[] KeyStream(byte[] box)
        {
            byte[] st = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                int j = (i + 1) & 0xFF;
                st[i] = box[(box[j] + box[(box[j] + j) & 0xFF]) & 0xFF];
            }
            return st;
        }

        /// <summary>由流密钥生成 256 字节循环密钥流（供自检/加密封装使用）</summary>
        public static byte[] MakeStream(byte[] rc4Key)
        {
            return KeyStream(BuildKeyBox(rc4Key));
        }

        static void XorInPlace(byte[] data, int start, byte[] stream)
        {
            for (int i = start; i < data.Length; i++)
                data[i] ^= stream[(i - start) & 0xFF];
        }

        public static string DetectFormat(byte[] a)
        {
            if (a.Length >= 4 && a[0] == 'f' && a[1] == 'L' && a[2] == 'a' && a[3] == 'C') return "flac";
            if (a.Length >= 3 && a[0] == 'I' && a[1] == 'D' && a[2] == '3') return "mp3";
            if (a.Length >= 2 && a[0] == 0xFF && (a[1] & 0xE0) == 0xE0) return "mp3";
            if (a.Length >= 4 && a[0] == 'O' && a[1] == 'g' && a[2] == 'g' && a[3] == 'S') return "ogg";
            if (a.Length >= 8 && a[4] == 'f' && a[5] == 't' && a[6] == 'y' && a[7] == 'p') return "m4a";
            if (a.Length >= 4 && a[0] == 'R' && a[1] == 'I' && a[2] == 'F' && a[3] == 'F') return "wav";
            return "bin";
        }

        public static string ExtOf(string fmt)
        {
            switch (fmt)
            {
                case "mp3": return ".mp3";
                case "flac": return ".flac";
                case "ogg": return ".ogg";
                case "m4a": return ".m4a";
                case "wav": return ".wav";
                default: return ".bin";
            }
        }

        static int ReadInt(byte[] d, int p)
        {
            return d[p] | (d[p + 1] << 8) | (d[p + 2] << 16) | (d[p + 3] << 24);
        }

        /// <summary>解析 ncm 文件，返回音频、封面、元信息</summary>
        public static NcmResult Parse(string path)
        {
            byte[] d = File.ReadAllBytes(path);
            if (d.Length < 32) throw new NcmException("文件太小，不是有效的 NCM");

            for (int i = 0; i < 8; i++)
                if (d[i] != Magic[i]) throw new NcmException("文件头不是 NCM 格式");

            int p = 10;
            int keyLen = ReadInt(d, p); p += 4;
            if (keyLen <= 0 || keyLen > 1 << 20 || p + keyLen > d.Length)
                throw new NcmException("密钥段长度异常");

            byte[] keyRaw = new byte[keyLen];
            for (int i = 0; i < keyLen; i++) keyRaw[i] = (byte)(d[p + i] ^ 0x64);
            p += keyLen;

            byte[] plain = AesEcbDecrypt(keyRaw, CoreKey);
            byte[] rc4Key;
            if (plain.Length > KeyPrefix.Length && StartsWith(plain, KeyPrefix))
            {
                rc4Key = new byte[plain.Length - KeyPrefix.Length];
                Array.Copy(plain, KeyPrefix.Length, rc4Key, 0, rc4Key.Length);
            }
            else rc4Key = plain;
            if (rc4Key.Length == 0) throw new NcmException("流密钥解析失败");

            // 元信息
            if (p + 4 > d.Length) throw new NcmException("文件被截断");
            int metaLen = ReadInt(d, p); p += 4;
            var r = new NcmResult();
            if (metaLen > 0 && p + metaLen <= d.Length)
            {
                byte[] mraw = new byte[metaLen];
                for (int i = 0; i < metaLen; i++) mraw[i] = (byte)(d[p + i] ^ 0x63);
                p += metaLen;
                if (StartsWith(mraw, MetaPrefix))
                {
                    try
                    {
                        string b64 = Encoding.UTF8.GetString(mraw, MetaPrefix.Length, mraw.Length - MetaPrefix.Length);
                        byte[] payload = Convert.FromBase64String(b64);
                        byte[] jsonBytes = null;
                        try { jsonBytes = AesEcbDecrypt(payload, MetaKey); }
                        catch { jsonBytes = AesEcbDecrypt(payload, CoreKey); }
                        string json = Encoding.UTF8.GetString(jsonBytes);
                        if (json.StartsWith("music:")) json = json.Substring(6);
                        FillMeta(r, json);
                    }
                    catch { /* 元信息解析失败不影响音频导出 */ }
                }
            }
            else if (metaLen > 0)
            {
                throw new NcmException("文件被截断（元信息不完整）");
            }

            // crc32(4) + gap(1) + cover_space(4) + cover_size(4)
            p += 5;
            if (p + 8 > d.Length) throw new NcmException("文件被截断（缺少封面信息）");
            int coverSpace = ReadInt(d, p); p += 4;
            int coverSize = ReadInt(d, p); p += 4;

            int coverEnd = p + coverSize;
            if (coverSize > 0 && coverEnd <= d.Length)
            {
                r.Cover = new byte[coverSize];
                Array.Copy(d, p, r.Cover, 0, coverSize);
                p = coverEnd;
            }
            if (coverSpace > coverSize) p += coverSpace - coverSize;

            if (p >= d.Length) throw new NcmException("文件中没有音频数据");
            int audioLen = d.Length - p;
            byte[] audio = new byte[audioLen];
            Array.Copy(d, p, audio, 0, audioLen);
            XorInPlace(audio, 0, KeyStream(BuildKeyBox(rc4Key)));

            r.Audio = audio;
            r.Format = DetectFormat(audio);
            return r;
        }

        static bool StartsWith(byte[] data, byte[] prefix)
        {
            if (data.Length < prefix.Length) return false;
            for (int i = 0; i < prefix.Length; i++)
                if (data[i] != prefix[i]) return false;
            return true;
        }

        static void FillMeta(NcmResult r, string json)
        {
            try
            {
                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var dict = ser.Deserialize<Dictionary<string, object>>(json);
                object v;
                if (dict.TryGetValue("musicName", out v) && v != null) r.Title = v.ToString();
                if (dict.TryGetValue("album", out v) && v != null) r.Album = v.ToString();
                if (dict.TryGetValue("duration", out v) && v != null)
                {
                    double dv;
                    if (double.TryParse(v.ToString(), out dv)) r.Duration = dv;
                }
                if (dict.TryGetValue("artist", out v) && v != null)
                {
                    var names = new List<string>();
                    var en = v as System.Collections.IEnumerable;
                    if (en != null && !(v is string))
                    {
                        foreach (object item in en)
                        {
                            string nm = FirstScalar(item);
                            if (!string.IsNullOrEmpty(nm)) names.Add(nm);
                        }
                    }
                    else
                    {
                        names.Add(v.ToString());
                    }
                    r.Artist = string.Join("、", names.ToArray());
                }
            }
            catch { }
        }

        /// <summary>从 ["歌手名", 123] 这类结构里取出第一个标量值</summary>
        static string FirstScalar(object item)
        {
            if (item == null) return null;
            if (item is string) return (string)item;
            var en = item as System.Collections.IEnumerable;
            if (en != null)
            {
                foreach (object x in en)
                {
                    if (x == null) continue;
                    if (x is string || !(x is System.Collections.IEnumerable)) return x.ToString();
                }
                return null;
            }
            return item.ToString();
        }

        public static string SafeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "未命名";
            var sb = new StringBuilder(name.Length);
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in name)
            {
                bool ok = true;
                foreach (char b in bad) if (c == b) { ok = false; break; }
                if (c == '、' || c == '\r' || c == '\n' || c == '\t') ok = true;
                sb.Append(ok ? c : '_');
            }
            string s = sb.ToString().Trim().TrimEnd('.');
            if (s.Length == 0) s = "未命名";
            if (s.Length > 150) s = s.Substring(0, 150);
            return s;
        }

        public static string OutputStem(string srcPath, NcmResult r, bool useMeta)
        {
            if (useMeta && !string.IsNullOrEmpty(r.Title))
            {
                if (!string.IsNullOrEmpty(r.Artist)) return SafeName(r.Artist + " - " + r.Title);
                return SafeName(r.Title);
            }
            return SafeName(Path.GetFileNameWithoutExtension(srcPath));
        }
    }

    public class NcmResult
    {
        public byte[] Audio;
        public byte[] Cover;
        public string Format = "bin";
        public string Title = "";
        public string Artist = "";
        public string Album = "";
        public double Duration;
    }

    public class NcmException : Exception
    {
        public NcmException(string msg) : base(msg) { }
    }
}
