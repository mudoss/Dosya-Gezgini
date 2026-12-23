using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Dosya_Gezgini
{
    // SharpCompress icin surum denetimi. Surum GitHub releases'ten denetlenir:
    // https://github.com/adamhathcock/sharpcompress/releases/latest
    // GitHub surumunde hazir dll dosyasi yoktur (yalniz kaynak vardir), bu yuzden
    // ayni surumun paketi NuGet'ten indirilir. Bagimliliklar da NuGet'ten sabit surumle iner.
    // Tum dosyalar exe yanina yazilir; ResolveEmbedded onlari gomulu kopyadan once yukler.
    // Eski dosyalar .bak-<surum> adiyla saklanir.
    // .NET Framework 4 icin en yeni calisir surum 0.50.x serisidir (1.0.0 desteklemez).
    static class Updater
    {
        static readonly string Flat = "https://api.nuget.org/v3-flatcontainer/";
        static readonly string GhRepo = "https://github.com/adamhathcock/sharpcompress";
        static readonly string GhApi = "https://api.github.com/repos/adamhathcock/sharpcompress";
        class Pkg { public string Id; public string Ver; public string[] Prefs; }
        static readonly Pkg[] Pkgs = {
            new Pkg { Id="SharpCompress", Ver=null, Prefs=new[] { "lib/net48/SharpCompress.dll", "lib/netstandard2.0/SharpCompress.dll" } },
            new Pkg { Id="Microsoft.Bcl.AsyncInterfaces", Ver="8.0.0", Prefs=new[] { "lib/net462/Microsoft.Bcl.AsyncInterfaces.dll", "lib/netstandard2.0/Microsoft.Bcl.AsyncInterfaces.dll" } },
            new Pkg { Id="System.Threading.Tasks.Extensions", Ver="4.5.4", Prefs=new[] { "lib/net461/System.Threading.Tasks.Extensions.dll", "lib/netstandard2.0/System.Threading.Tasks.Extensions.dll" } },
            new Pkg { Id="System.Text.Encoding.CodePages", Ver="8.0.0", Prefs=new[] { "lib/net462/System.Text.Encoding.CodePages.dll", "lib/netstandard2.0/System.Text.Encoding.CodePages.dll" } },
            new Pkg { Id="System.Memory", Ver="4.5.5", Prefs=new[] { "lib/net461/System.Memory.dll", "lib/net462/System.Memory.dll", "lib/netstandard2.0/System.Memory.dll" } },
            new Pkg { Id="System.Buffers", Ver="4.5.1", Prefs=new[] { "lib/netstandard2.0/System.Buffers.dll" } },
            new Pkg { Id="System.Runtime.CompilerServices.Unsafe", Ver="6.0.0", Prefs=new[] { "lib/net461/System.Runtime.CompilerServices.Unsafe.dll", "lib/netstandard2.0/System.Runtime.CompilerServices.Unsafe.dll" } },
            new Pkg { Id="System.Numerics.Vectors", Ver="4.5.0", Prefs=new[] { "lib/net46/System.Numerics.Vectors.dll", "lib/netstandard2.0/System.Numerics.Vectors.dll" } }
        };
        static string currentVer;
        static bool running;

        public static string SideDllPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SharpCompress.dll");
        }

        public static string CurrentVersion()
        {
            if (currentVer != null) return currentVer;
            try
            {
                string side = SideDllPath();
                if (File.Exists(side)) return currentVer = AssemblyName.GetAssemblyName(side).Version.ToString();
            }
            catch { }
            try
            {
                using (var st = typeof(App).Assembly.GetManifestResourceStream("SharpCompress.dll"))
                {
                    if (st != null)
                    {
                        string tmp = Path.Combine(Path.GetTempPath(), "dg-sc-" + Guid.NewGuid().ToString("N") + ".dll");
                        using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write))
                            st.CopyTo(fs);
                        try { return currentVer = AssemblyName.GetAssemblyName(tmp).Version.ToString(); }
                        finally { try { File.Delete(tmp); } catch { } }
                    }
                }
            }
            catch { }
            return currentVer = Settings.ScVer.Length > 0 ? Settings.ScVer : "0.23.0";
        }

        static Version ParseVer(string s)
        {
            if (string.IsNullOrEmpty(s)) return new Version(0, 0);
            try { return new Version(s); } catch { }
            try
            {
                var parts = s.Split('.');
                var nums = new int[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    string p = parts[i], d = "";
                    foreach (char c in p) { if (char.IsDigit(c)) d += c; else break; }
                    nums[i] = d.Length > 0 ? int.Parse(d) : 0;
                }
                if (nums.Length == 1) return new Version(nums[0], 0);
                if (nums.Length == 2) return new Version(nums[0], nums[1]);
                if (nums.Length == 3) return new Version(nums[0], nums[1], nums[2]);
                return new Version(nums[0], nums[1], nums[2], nums[3]);
            }
            catch { return new Version(0, 0); }
        }

        static void Tls()
        {
            try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; } catch { }
        }

        // En yeni uyumlu surum: GitHub releases listesinden 0.50.x serisi icinde en yuksek karali surum.
        // 1.0.0 ve ustu .NET Framework 4'u desteklemez, o yuzden atlanir.
        static string LatestCompatible()
        {
            Tls();
            string json;
            using (var wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "Dosya Gezgini";
                wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                json = wc.DownloadString(GhApi + "/releases?per_page=30");
            }
            string best = null; Version bestV = null;
            int i = 0;
            while (true)
            {
                int a = json.IndexOf("\"tag_name\"", i);
                if (a < 0) break;
                int b = json.IndexOf('"', a + 11);
                if (b < 0) break;
                int c = json.IndexOf('"', b + 1);
                if (c < 0) break;
                string tok = json.Substring(b + 1, c - b - 1);
                i = c + 1;
                if (tok.IndexOf('-') >= 0) continue; // on surumler (beta) atlanir
                Version v = ParseVer(tok);
                if (v.Major != 0 || v.Minor < 50) continue; // 0.50.x alti: eski API, 1.0.0: desteksiz
                if (bestV == null || v > bestV) { bestV = v; best = tok; }
            }
            if (best == null)
            {
                // Yedek: GitHub latest yonlendirmesi
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(GhRepo + "/releases/latest");
                    req.UserAgent = "Dosya Gezgini";
                    req.AllowAutoRedirect = false;
                    req.GetResponse().Close();
                }
                catch (WebException we)
                {
                    var resp = we.Response as HttpWebResponse;
                    if (resp != null)
                    {
                        string loc = resp.Headers["Location"];
                        if (!string.IsNullOrEmpty(loc))
                        {
                            int t = loc.LastIndexOf("/tag/");
                            if (t >= 0) best = loc.Substring(t + 5);
                        }
                    }
                }
            }
            return best;
        }

        static string ShortVer(string v)
        {
            var p = ParseVer(v);
            if (p.Revision > 0) return p.ToString();
            return p.Major + "." + p.Minor + "." + p.Build;
        }

        static byte[] FetchFromZip(string url, Pkg pkg)
        {
            Tls();
            string tmpZip = Path.Combine(Path.GetTempPath(), "dg-" + pkg.Id.ToLowerInvariant() + ".zip");
            using (var wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "Dosya Gezgini";
                wc.Headers[HttpRequestHeader.Accept] = "application/octet-stream";
                wc.DownloadFile(url, tmpZip);
            }
            byte[] dll = null;
            // ZipFile sinifi System.IO.Compression.FileSystem'da; build.bat onu eklemez.
            using (var fs = new FileStream(tmpZip, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var za = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                foreach (string pref in pkg.Prefs)
                {
                    foreach (var e in za.Entries)
                    {
                        if (string.Equals(NormName(e.FullName), pref, StringComparison.OrdinalIgnoreCase))
                        {
                            dll = ReadAll(e);
                            break;
                        }
                    }
                    if (dll != null) break;
                }
                if (dll == null) // paket icindeki ilk uyumlu dll
                {
                    string want = "/" + pkg.Id.ToLowerInvariant() + ".dll";
                    foreach (var e in za.Entries)
                    {
                        string n = NormName(e.FullName).ToLowerInvariant();
                        if (n.EndsWith(want) && (n.IndexOf("net4") >= 0 || n.IndexOf("netstandard2.0") >= 0))
                        {
                            dll = ReadAll(e);
                            break;
                        }
                    }
                }
            }
            try { File.Delete(tmpZip); } catch { }
            return dll;
        }

        static string NormName(string n) { return n.Replace('\\', '/'); }

        static byte[] ReadAll(ZipArchiveEntry e)
        {
            using (var s = e.Open())
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        static byte[] FetchDll(Pkg pkg, string ver)
        {
            byte[] dll = null;
            // Surum GitHub'dan denetlenir; paket (hazir net48 dll iceren) NuGet'ten indirilir.
            {
                string id = pkg.Id.ToLowerInvariant(), vv = ver.ToLowerInvariant();
                string url = Flat + id + "/" + vv + "/" + id + "." + vv + ".nupkg";
                dll = FetchFromZip(url, pkg);
            }
            if (dll == null) throw new Exception(pkg.Id + Theme.L(" paketi icinde uyumlu dll bulunamadi"," package does not contain a compatible dll"));
            return dll;
        }

        static void InstallFile(string fileName, byte[] dll)
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            string dest = Path.Combine(dir, fileName);
            if (File.Exists(dest))
            {
                try
                {
                    string old = AssemblyName.GetAssemblyName(dest).Version.ToString();
                    File.Copy(dest, dest + ".bak-" + old, true);
                }
                catch { }
            }
            string tmp = dest + ".new";
            File.WriteAllBytes(tmp, dll);
            try { AssemblyName.GetAssemblyName(tmp); }
            catch { try { File.Delete(tmp); } catch { } throw new Exception(fileName + Theme.L(" dogrulanamadi"," could not be validated")); }
            File.Copy(tmp, dest, true);
            try { File.Delete(tmp); } catch { }
        }

        // En yeni uyumlu surumu ve bagimliliklarini indirip exe yanina kurar.
        static string DownloadAndInstall(string ver)
        {
            foreach (var pkg in Pkgs)
            {
                string v = pkg.Ver ?? ver;
                byte[] dll = FetchDll(pkg, v);
                InstallFile(pkg.Id + ".dll", dll);
            }
            currentVer = null;
            Settings.ScVer = ShortVer(ver);
            Settings.Save();
            return Settings.ScVer;
        }

        // Asenkron denetim. done (msg, ok) cagrilir: ok=true yeni surum kuruldu ya da zaten guncel.
        public static void CheckNow(Form owner, Action<string, bool> done)
        {
            if (running)
            {
                if (done != null) done(Theme.L("Denetim sürüyor...", "Check in progress..."), false);
                return;
            }
            running = true;
            Task.Run(delegate
            {
                string msg; bool ok;
                try
                {
                    string cur = CurrentVersion();
                    string latest = LatestCompatible();
                    if (latest == null) throw new Exception(Theme.L("Sürüm listesi okunamadı","Version list could not be read"));
                    if (ParseVer(latest) <= ParseVer(cur))
                    {
                        // Bagimlilik dosyalari eksikse yine de kur (ilk guncellemede gerekir)
                        msg = Theme.L("SharpCompress güncel. Sürüm: ", "SharpCompress is up to date. Version: ") + ShortVer(cur);
                        ok = true;
                        Settings.ScVer = ShortVer(cur);
                        Settings.Save();
                    }
                    else
                    {
                        string nv = DownloadAndInstall(latest);
                        msg = Theme.L("Yeni sürüm indirildi: ", "New version downloaded: ") + nv + ". " +
                              Theme.L("Uygulamayı yeniden başlattığınızda etkin olur.", "It takes effect after you restart the app.");
                        ok = true;
                    }
                }
                catch (Exception ex)
                {
                    msg = Theme.L("Denetlenemedi. İnternet bağlantınızı kontrol edin. (", "Could not check. Check your internet connection. (") + ex.Message + ")";
                    ok = false;
                }
                running = false;
                if (done != null)
                {
                    try
                    {
                        if (owner != null && owner.IsHandleCreated && !owner.IsDisposed)
                            owner.BeginInvoke((Action)delegate { done(msg, ok); });
                        else done(msg, ok);
                    }
                    catch { }
                }
            });
        }

        // Acilista arka planda, gunde en fazla bir kez denetler.
        public static void AutoCheckAsync()
        {
            try
            {
                if (!Settings.ScAuto) return;
                long next = Settings.ScNextTicks;
                if (next > DateTime.UtcNow.Ticks) return;
                Settings.ScNextTicks = DateTime.UtcNow.Ticks + TimeSpan.FromDays(1).Ticks;
                Settings.Save();
            }
            catch { return; }
            CheckNow(null, delegate(string msg, bool ok)
            {
                if (!ok) return;
                if (msg.IndexOf("indirildi", StringComparison.Ordinal) < 0 && msg.IndexOf("downloaded", StringComparison.OrdinalIgnoreCase) < 0) return;
                App.Post(delegate
                {
                    var f = App.LastActive;
                    if (f != null && !f.IsDisposed) Dialogs.Message(f, Theme.L("Güncelleme", "Update"), msg);
                });
            });
        }
    }
}
