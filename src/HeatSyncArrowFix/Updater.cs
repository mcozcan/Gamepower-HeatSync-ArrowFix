// Update check / install from the GitHub releases of this project.
//  * asks api.github.com for the latest release, compares its tag (vX.Y.Z) with this build
//  * downloads HeatSync-ArrowFix-vX.Y.Z.zip and its .sha256 asset; installs ONLY if the hash matches
//  * swaps the files next to the running exe (running files are renamed to *.old, Windows allows that),
//    the caller then restarts the program; *.old files are removed on the next start
//  * never touches the user's HeatSync-ArrowFix.ini, config\ or the patched core (usb_hid.dll)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HeatSyncArrowFix
{
    static class Updater
    {
        public const string Repo = "mcozcan/Gamepower-HeatSync-ArrowFix";
        public const string ReleasesPage = "https://github.com/" + Repo + "/releases";
        const string ApiLatest = "https://api.github.com/repos/" + Repo + "/releases/latest";

        // files of the release package that replace this folder's copies (the .ini is only added when missing)
        static readonly string[] PackageFiles = { "HeatSync-ArrowFix.exe", "HeatSyncFix.dll", "dnlib.dll", "BENIOKU.txt", "LICENSE.txt" };

        public sealed class Release
        {
            public Version Version;
            public string Tag, ZipUrl, ShaUrl, PageUrl, Notes;
        }

        public static Version Current
        {
            get
            {
                var a = Assembly.GetExecutingAssembly();
                var info = (AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(a, typeof(AssemblyInformationalVersionAttribute));
                Version v;
                return info != null && Version.TryParse(info.InformationalVersion, out v) ? v : a.GetName().Version;
            }
        }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "HeatSync-ArrowFix/" + Current;
            return wc;
        }

        static Version ParseTag(string tag)
        {
            var m = Regex.Match(tag ?? "", @"^v?(\d+\.\d+(\.\d+)?)$");
            Version v;
            return m.Success && Version.TryParse(m.Groups[1].Value, out v) ? v : null;
        }

        static bool IsGitHubUrl(string url)
        {
            Uri u;
            return Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == Uri.UriSchemeHttps
                && (u.Host == "github.com" || u.Host == "api.github.com");
        }

        /// Latest published release if it is newer than this build, otherwise null. Throws on network/format errors.
        public static Release CheckNewer()
        {
            string json;
            using (var wc = Client())
            {
                wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                json = wc.DownloadString(ApiLatest);
            }
            var root = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            var tag = root.ContainsKey("tag_name") ? root["tag_name"] as string : null;
            var ver = ParseTag(tag);
            if (ver == null) throw new InvalidDataException("Sürüm etiketi okunamadı: " + tag);
            if (ver <= Current) return null;

            var r = new Release
            {
                Version = ver,
                Tag = tag,
                PageUrl = root.ContainsKey("html_url") ? root["html_url"] as string : ReleasesPage,
                Notes = root.ContainsKey("body") ? root["body"] as string : null
            };
            var assets = root.ContainsKey("assets") ? root["assets"] as System.Collections.ArrayList : null;
            if (assets != null)
                foreach (Dictionary<string, object> a in assets)
                {
                    var name = a["name"] as string; var url = a["browser_download_url"] as string;
                    if (name == null || !IsGitHubUrl(url)) continue;
                    if (name.Equals("HeatSync-ArrowFix-" + tag + ".zip", StringComparison.OrdinalIgnoreCase)) r.ZipUrl = url;
                    else if (name.Equals("HeatSync-ArrowFix-" + tag + ".zip.sha256", StringComparison.OrdinalIgnoreCase)) r.ShaUrl = url;
                }
            return r;
        }

        /// true when the release carries both the package and its checksum (needed for an automatic install)
        public static bool CanInstall(Release r) { return r != null && r.ZipUrl != null && r.ShaUrl != null; }

        /// Downloads, verifies and swaps the files in <paramref name="dir"/>. The caller restarts the program afterwards.
        public static void Install(Release r, string dir, Action<string> log)
        {
            if (!CanInstall(r)) throw new InvalidOperationException("Bu sürümde otomatik kurulum dosyaları yok; GitHub sayfasından indirin.");
            string work = Path.Combine(Path.GetTempPath(), "HeatSync-ArrowFix-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                string zip = Path.Combine(work, "package.zip");
                string expected;
                using (var wc = Client())
                {
                    expected = wc.DownloadString(r.ShaUrl).Trim().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    wc.DownloadFile(r.ZipUrl, zip);
                }
                if (expected == null || !Regex.IsMatch(expected, "^[0-9A-Fa-f]{64}$")) throw new InvalidDataException("Sağlama dosyası geçersiz.");
                string actual;
                using (var s = SHA256.Create()) using (var f = File.OpenRead(zip))
                    actual = BitConverter.ToString(s.ComputeHash(f)).Replace("-", "");
                if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("İndirilen paketin SHA-256 değeri tutmuyor; güncelleme kurulmadı.");
                log("update: package " + r.Tag + " sha256 ok " + actual);

                string unz = Path.Combine(work, "x");
                ZipFile.ExtractToDirectory(zip, unz);
                string src = Directory.GetFiles(unz, "HeatSync-ArrowFix.exe", SearchOption.AllDirectories).Select(Path.GetDirectoryName).FirstOrDefault();
                if (src == null) throw new InvalidDataException("Pakette HeatSync-ArrowFix.exe yok.");
                var newName = AssemblyName.GetAssemblyName(Path.Combine(src, "HeatSync-ArrowFix.exe"));
                if (newName.Name != "HeatSync-ArrowFix") throw new InvalidDataException("Paketteki program beklenen program değil.");
                foreach (var f in new[] { "HeatSync-ArrowFix.exe", "HeatSyncFix.dll", "dnlib.dll" })
                    if (!File.Exists(Path.Combine(src, f))) throw new InvalidDataException("Pakette eksik dosya: " + f);

                // swap: rename the current files (may be in use) to *.old, copy the new ones; roll back on any error
                var moved = new List<string>();
                try
                {
                    foreach (var f in PackageFiles)
                    {
                        string from = Path.Combine(src, f), to = Path.Combine(dir, f);
                        if (!File.Exists(from)) continue;
                        if (File.Exists(to))
                        {
                            string old = to + ".old";
                            if (File.Exists(old)) { try { File.SetAttributes(old, FileAttributes.Normal); File.Delete(old); } catch { old = to + "." + DateTime.Now.Ticks + ".old"; } }
                            File.Move(to, old);
                            moved.Add(to + "|" + old);
                        }
                        File.Copy(from, to, false);
                    }
                }
                catch
                {
                    foreach (var m in Enumerable.Reverse(moved))
                    {
                        var p = m.Split('|');
                        try { if (File.Exists(p[0])) File.Delete(p[0]); File.Move(p[1], p[0]); } catch (Exception ex) { log("update rollback failed for " + p[0] + ": " + ex.Message); }
                    }
                    throw;
                }
                string ini = Path.Combine(dir, "HeatSync-ArrowFix.ini");
                if (!File.Exists(ini) && File.Exists(Path.Combine(src, "HeatSync-ArrowFix.ini"))) File.Copy(Path.Combine(src, "HeatSync-ArrowFix.ini"), ini);
                log("update: installed " + r.Tag + " into " + dir);
            }
            finally
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }

        /// leftovers of the previous update (the old exe/dlls were still running then)
        public static void CleanupOld(string dir, Action<string> log)
        {
            foreach (var f in Directory.GetFiles(dir, "*.old"))
            {
                var baseName = Path.GetFileName(f);
                if (!PackageFiles.Any(p => baseName.StartsWith(p + ".", StringComparison.OrdinalIgnoreCase))) continue;
                try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); log("removed " + baseName); } catch { }
            }
        }
    }
}
