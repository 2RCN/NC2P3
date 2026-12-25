using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace NcmTool
{
    public class ConvertOptions
    {
        public bool ToMp3 = true;          // true=输出 MP3；false=保留原始格式
        public string OutDir;              // 指定输出目录，null 表示与源文件同目录
        public bool KeepTree = true;
        public bool UseMetaName = true;    // 用"歌手 - 歌名"命名
        public bool WriteCover = true;
        public bool DeleteSource = false;
        public int Conflict = 0;           // 0=自动重命名 1=覆盖 2=跳过
        public string Bitrate = "320k";
    }

    public static class Converter
    {
        public static string FindFfmpeg()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates = {
                Path.Combine(exeDir, "bin", "ffmpeg.exe"),
                Path.Combine(exeDir, "ffmpeg.exe"),
                Path.Combine(exeDir, "..", "bin", "ffmpeg.exe")
            };
            foreach (string c in candidates)
                if (File.Exists(c)) return Path.GetFullPath(c);
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in path.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    string f = Path.Combine(dir.Trim(), "ffmpeg.exe");
                    if (File.Exists(f)) return f;
                }
                catch { }
            }
            return null;
        }

        // ---------------- ID3 标签 ----------------
        static int Unsynch(byte[] b, int p)
        {
            return (b[p] & 0x7F) << 21 | (b[p + 1] & 0x7F) << 14 | (b[p + 2] & 0x7F) << 7 | (b[p + 3] & 0x7F);
        }

        static byte[] Synch(int n)
        {
            return new byte[] {
                (byte)((n >> 21) & 0x7F), (byte)((n >> 14) & 0x7F),
                (byte)((n >> 7) & 0x7F), (byte)(n & 0x7F)
            };
        }

        public static int Id3Size(byte[] d)
        {
            if (d.Length < 10 || d[0] != 'I' || d[1] != 'D' || d[2] != '3') return 0;
            return 10 + Unsynch(d, 6);
        }

        /// <summary>把封面写进 ID3v2.3 标签，音频帧字节保持原样</summary>
        public static byte[] InjectCover(byte[] audio, byte[] cover)
        {
            if (cover == null || cover.Length == 0) return audio;
            int tagLen = Id3Size(audio);
            var frames = new List<byte[]>();
            if (tagLen > 0 && tagLen <= audio.Length)
            {
                int pos = 10;
                while (pos + 10 <= tagLen)
                {
                    if (audio[pos] == 0) break;
                    string id = Encoding.ASCII.GetString(audio, pos, 4);
                    int fsz = (audio[pos + 4] << 24) | (audio[pos + 5] << 16) | (audio[pos + 6] << 8) | audio[pos + 7];
                    if (fsz < 0 || pos + 10 + fsz > tagLen) break;
                    if (id != "APIC")
                    {
                        byte[] frame = new byte[10 + fsz];
                        Array.Copy(audio, pos, frame, 0, frame.Length);
                        frames.Add(frame);
                    }
                    pos += 10 + fsz;
                }
            }

            string mime = (cover.Length >= 4 && cover[0] == 0x89 && cover[1] == 'P' && cover[2] == 'N' && cover[3] == 'G')
                ? "image/png" : "image/jpeg";
            byte[] mimeBytes = Encoding.ASCII.GetBytes(mime);
            int payloadLen = 1 + mimeBytes.Length + 1 + 1 + 1 + cover.Length;
            byte[] apic = new byte[10 + payloadLen];
            Encoding.ASCII.GetBytes("APIC").CopyTo(apic, 0);
            apic[4] = 0; apic[5] = 0; apic[6] = 0; apic[7] = 0;   // 大小稍后回填
            apic[8] = 0; apic[9] = 0;
            int q = 10;
            apic[q++] = 0;                                        // latin1
            Array.Copy(mimeBytes, 0, apic, q, mimeBytes.Length); q += mimeBytes.Length;
            apic[q++] = 0;                                        // mime 结束符
            apic[q++] = 3;                                        // 封面类型：封面正面
            apic[q++] = 0;                                        // 描述结束符
            Array.Copy(cover, 0, apic, q, cover.Length);
            int bodyLen = payloadLen;
            apic[4] = (byte)((bodyLen >> 24) & 0xFF);
            apic[5] = (byte)((bodyLen >> 16) & 0xFF);
            apic[6] = (byte)((bodyLen >> 8) & 0xFF);
            apic[7] = (byte)(bodyLen & 0xFF);
            frames.Add(apic);

            int total = 0;
            foreach (var f in frames) total += f.Length;
            int pad = 1024;
            byte[] tag = new byte[10 + total + pad];
            tag[0] = (byte)'I'; tag[1] = (byte)'D'; tag[2] = (byte)'3';
            tag[3] = 3; tag[4] = 0; tag[5] = 0;
            Synch(total + pad).CopyTo(tag, 6);
            int off = 10;
            foreach (var f in frames) { f.CopyTo(tag, off); off += f.Length; }

            int restStart = tagLen;
            byte[] result = new byte[tag.Length + (audio.Length - restStart)];
            tag.CopyTo(result, 0);
            Array.Copy(audio, restStart, result, tag.Length, audio.Length - restStart);
            return result;
        }

        // ---------------- 路径与冲突 ----------------
        public static string UniquePath(string path)
        {
            if (!File.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path);
            string stem = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);
            for (int i = 1; i < 10000; i++)
            {
                string cand = Path.Combine(dir, string.Format("{0} ({1}){2}", stem, i, ext));
                if (!File.Exists(cand)) return cand;
            }
            return path;
        }

        public static string TargetDir(string src, string srcRoot, ConvertOptions o)
        {
            if (o.OutDir == null) return Path.GetDirectoryName(src);
            if (!o.KeepTree || string.IsNullOrEmpty(srcRoot)) return o.OutDir;
            string rel = Path.GetDirectoryName(src);
            string rootFull = Path.GetFullPath(srcRoot);
            string dirFull = Path.GetFullPath(rel);
            if (!dirFull.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) return o.OutDir;
            string sub = dirFull.Substring(rootFull.Length).TrimStart('\\', '/');
            return sub.Length == 0 ? o.OutDir : Path.Combine(o.OutDir, sub);
        }

        // ---------------- ffmpeg ----------------
        public static void FfmpegToMp3(string ffmpeg, string input, string output, string bitrate)
        {
            var psi = new ProcessStartInfo(ffmpeg)
            {
                Arguments = string.Format("-y -hide_banner -loglevel error -i \"{0}\" -vn -c:a libmp3lame -b:a {1} \"{2}\"",
                                          input, bitrate, output),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            using (var p = Process.Start(psi))
            {
                string err = p.StandardError.ReadToEnd();
                if (!p.WaitForExit(600000))
                {
                    try { p.Kill(); } catch { }
                    throw new Exception("ffmpeg 转码超时");
                }
                if (p.ExitCode != 0)
                    throw new Exception("ffmpeg 转码失败：" + (err.Length > 300 ? err.Substring(0, 300) : err));
            }
        }

        // ---------------- 单个文件转换 ----------------
        public static string ConvertOne(string src, string srcRoot, ConvertOptions o, out string outPath)
        {
            outPath = null;
            if (!File.Exists(src)) throw new Exception("文件不存在");
            if (new FileInfo(src).Length == 0) throw new Exception("空文件");

            NcmResult r = NcmCore.Parse(src);
            if (r.Format == "bin") throw new NcmException("无法识别的音频格式，可能不是有效的 NCM");

            bool needTranscode = o.ToMp3 && r.Format != "mp3" &&
                                 (r.Format == "flac" || r.Format == "wav" || r.Format == "ogg" || r.Format == "m4a");
            string outFmt = needTranscode ? "mp3" : (o.ToMp3 ? "mp3" : r.Format);
            if (!o.ToMp3 && r.Format == "bin") outFmt = "bin";

            string stem = NcmCore.OutputStem(src, r, o.UseMetaName);
            string dir = TargetDir(src, srcRoot, o);
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, stem + NcmCore.ExtOf(outFmt));

            if (File.Exists(target))
            {
                if (o.Conflict == 2) return "skipped，同名文件已存在";
                if (o.Conflict == 0) target = UniquePath(target);
            }

            if (needTranscode)
            {
                string ffmpeg = FindFfmpeg();
                if (ffmpeg == null)
                    throw new Exception("需要 ffmpeg 把 FLAC 转成 MP3，请把 ffmpeg.exe 放到程序目录的 bin 文件夹");
                string tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".flac");
                try
                {
                    File.WriteAllBytes(tmp, r.Audio);
                    FfmpegToMp3(ffmpeg, tmp, target, o.Bitrate);
                }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
                if (o.WriteCover && r.Cover != null && r.Cover.Length > 0)
                {
                    try { File.WriteAllBytes(target, InjectCover(File.ReadAllBytes(target), r.Cover)); }
                    catch { }
                }
                outPath = target;
                if (o.DeleteSource) TryDelete(src);
                return string.Format("FLAC→MP3 {0}（有损转码）", o.Bitrate);
            }

            byte[] audio = r.Audio;
            if (o.WriteCover && r.Cover != null && r.Cover.Length > 0 && outFmt == "mp3")
            {
                try { audio = InjectCover(audio, r.Cover); }
                catch { }
            }
            File.WriteAllBytes(target, audio);
            outPath = target;
            if (o.DeleteSource) TryDelete(src);
            return outFmt == "mp3" ? "无损导出（MP3 原样，已补封面信息）" : "无损导出（保持 " + outFmt.ToUpper() + "）";
        }

        static void TryDelete(string path)
        {
            try { File.Delete(path); } catch { }
        }
    }
}
