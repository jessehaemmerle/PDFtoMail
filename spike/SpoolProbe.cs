// =====================================================================================
//  SpoolProbe – WEGWERF-SPIKE fuer Phase 2 (ADR-0001, Variante C). KEIN Produktivcode.
//
//  Prueft auf einer TEST-VM, ob ein Standardbenutzer
//    - Auftraege einer angehaltenen MPTPDF-Warteschlange sieht und benachrichtigt wird (H1),
//    - seinen eigenen Auftrag per ReadPrinter als XPS lesen kann (H2),
//    - fremde Auftraege NICHT lesen/loeschen kann (H3),
//    - XPS per XPS_PASS + pOutputFile dialogfrei zu PDF rendern kann (H4),
//    - seinen Auftrag loeschen kann (H5),
//    - unter RDS-Last nur eigene Auftraege korrekt verarbeitet (H6/H7),
//    - als Aufraeum-Aufgabe (LOCAL SERVICE + Task-SID) alte Auftraege loeschen kann (F7).
//
//  Bewusst C# 5, damit es mit dem in Windows enthaltenen csc.exe gebaut werden kann
//  (siehe build.cmd). Kein Outlook, kein Netzwerk.
// =====================================================================================
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace PtoSpike
{
    internal static class Native
    {
        public const uint PRINTER_CHANGE_JOB = 0x0000FF00;
        public const uint JOB_CONTROL_DELETE = 5;
        public const uint PRINTER_STATUS_PAUSED = 0x1;
        public const int ERROR_INSUFFICIENT_BUFFER = 122;
        public const int ERROR_ALREADY_EXISTS = 183;
        public const uint WAIT_OBJECT_0 = 0;
        public static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEMTIME
        {
            public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct JOB_INFO_2
        {
            public uint JobId;
            public string pPrinterName, pMachineName, pUserName, pDocument, pNotifyName,
                          pDatatype, pPrintProcessor, pParameters, pDriverName;
            public IntPtr pDevMode;
            public string pStatus;
            public IntPtr pSecurityDescriptor;
            public uint Status, Priority, Position, StartTime, UntilTime, TotalPages, Size;
            public SYSTEMTIME Submitted;
            public uint Time, PagesPrinted;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct PRINTER_INFO_2
        {
            public string pServerName, pPrinterName, pShareName, pPortName, pDriverName, pComment, pLocation;
            public IntPtr pDevMode;
            public string pSepFile, pPrintProcessor, pDatatype, pParameters;
            public IntPtr pSecurityDescriptor;
            public uint Attributes, Priority, DefaultPriority, StartTime, UntilTime, Status, cJobs, AveragePPM;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public class DOC_INFO_1
        {
            public string pDocName;
            public string pOutputFile;
            public string pDatatype;
        }

        [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool OpenPrinter(string pPrinterName, out IntPtr phPrinter, IntPtr pDefault);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool ClosePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", EntryPoint = "EnumJobsW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool EnumJobs(IntPtr hPrinter, uint firstJob, uint noJobs, uint level,
            IntPtr pJob, uint cbBuf, out uint pcbNeeded, out uint pcReturned);

        [DllImport("winspool.drv", EntryPoint = "GetPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool GetPrinter(IntPtr hPrinter, uint level, IntPtr pPrinter, uint cbBuf, out uint pcbNeeded);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool ReadPrinter(IntPtr hPrinter, [Out] byte[] pBuf, uint cbBuf, out uint pNoBytesRead);

        [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern int StartDocPrinter(IntPtr hPrinter, uint level, [In] DOC_INFO_1 pDocInfo);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool StartPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool EndPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool EndDocPrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool WritePrinter(IntPtr hPrinter, byte[] pBuf, uint cbBuf, out uint pcWritten);

        [DllImport("winspool.drv", EntryPoint = "SetJobW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool SetJob(IntPtr hPrinter, uint jobId, uint level, IntPtr pJob, uint command);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern IntPtr FindFirstPrinterChangeNotification(IntPtr hPrinter, uint fdwFilter,
            uint fdwOptions, IntPtr pPrinterNotifyOptions);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool FindNextPrinterChangeNotification(IntPtr hChange, out uint pdwChange,
            IntPtr pvReserved, IntPtr ppPrinterNotifyInfo);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool FindClosePrinterChangeNotification(IntPtr hChange);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", EntryPoint = "CreateBoundaryDescriptorW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateBoundaryDescriptor(string name, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool AddSIDToBoundaryDescriptor(ref IntPtr boundaryDescriptor, IntPtr requiredSid);

        [DllImport("kernel32.dll", EntryPoint = "CreatePrivateNamespaceW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr CreatePrivateNamespace(IntPtr lpPrivateNamespaceAttributes,
            IntPtr lpBoundaryDescriptor, string lpAliasPrefix);

        [DllImport("kernel32.dll", EntryPoint = "OpenPrivateNamespaceW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr OpenPrivateNamespace(IntPtr lpBoundaryDescriptor, string lpAliasPrefix);

        [DllImport("kernel32.dll", EntryPoint = "CreateMutexW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateMutex(IntPtr lpMutexAttributes, bool bInitialOwner, string lpName);

        public static Win32Exception Error(string what)
        {
            int code = Marshal.GetLastWin32Error();
            return new Win32Exception(code, what + " fehlgeschlagen: Win32 " + code + " (" + new Win32Exception(code).Message + ")");
        }
    }

    internal sealed class JobInfo
    {
        public uint Id;
        public string User;
        public string Machine;
        public string Document;
        public string Datatype;
        public uint Status;
        public uint TotalPages;
        public uint Size;
        public DateTime SubmittedUtc;

        public string Key { get { return Id + "@" + SubmittedUtc.Ticks; } }

        public static string DecodeStatus(uint s)
        {
            string[] names = { "PAUSED", "ERROR", "DELETING", "SPOOLING", "PRINTING", "OFFLINE", "PAPEROUT",
                               "PRINTED", "DELETED", "BLOCKED_DEVQ", "USER_INTERVENTION", "RESTART", "COMPLETE",
                               "RETAINED", "RENDERING_LOCALLY" };
            var parts = new List<string>();
            for (int i = 0; i < names.Length; i++)
                if ((s & (1u << i)) != 0) parts.Add(names[i]);
            return "0x" + s.ToString("X") + (parts.Count > 0 ? " " + string.Join("|", parts.ToArray()) : "");
        }
    }

    internal static class Program
    {
        private static string _hold = "PDF an Outlook (Spike)";
        private static string _render = "PTO Render (Spike)";
        private const long MaxJobBytes = 200L * 1024 * 1024;
        private static readonly string LogDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PTO-Spike");
        private static readonly string TempRoot = Path.Combine(Path.GetTempPath(), "PTO-Spike");

        private static int Main(string[] argv)
        {
            var pos = new List<string>();
            var flags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < argv.Length; i++)
            {
                if (argv[i].StartsWith("--"))
                {
                    string name = argv[i].Substring(2);
                    string val = "true";
                    if (i + 1 < argv.Length && !argv[i + 1].StartsWith("--") && IsValueFlag(name)) val = argv[++i];
                    flags[name] = val;
                }
                else pos.Add(argv[i]);
            }
            if (flags.ContainsKey("hold")) _hold = flags["hold"];
            if (flags.ContainsKey("render")) _render = flags["render"];
            if (pos.Count == 0) return Usage();

            string cmd = pos[0].ToLowerInvariant();
            try
            {
                switch (cmd)
                {
                    case "whoami": return CmdWhoAmI(flags.ContainsKey("log"));
                    case "status": return CmdStatus();
                    case "list": return CmdList();
                    case "watch": return CmdWatch(IntFlag(flags, "seconds", 120));
                    case "read": Need(pos, 3); return CmdRead(uint.Parse(pos[1]), pos[2]);
                    case "inspect": Need(pos, 2); return CmdInspect(pos[1], pos.Count > 2 ? pos[2] : null);
                    case "render": Need(pos, 3); return CmdRender(pos[1], pos[2], Flag(flags, "datatype", "XPS_PASS"), flags.ContainsKey("with-pages"));
                    case "delete": Need(pos, 2); return CmdDelete(uint.Parse(pos[1]));
                    case "submit": Need(pos, 2); return CmdSubmit(int.Parse(pos[1]), IntFlag(flags, "pages", 1));
                    case "process": return CmdProcess(IntFlag(flags, "minutes", 10), flags.ContainsKey("probe-foreign"),
                                                       Flag(flags, "datatype", "XPS_PASS"), flags.ContainsKey("with-pages"));
                    case "probe-foreign": Need(pos, 2); return CmdProbeForeign(uint.Parse(pos[1]), flags.ContainsKey("try-delete"));
                    case "squat-ns": Need(pos, 2); return CmdSquatNamespace(pos[1], IntFlag(flags, "seconds", 600));
                    case "owner": Need(pos, 2); return CmdOwner(pos[1]);
                    case "purge": return CmdPurge(IntFlag(flags, "older-than-minutes", 60));
                    case "cleanup": return CmdCleanup();
                    default: return Usage();
                }
            }
            catch (Exception ex)
            {
                Log(cmd, "", "", "", "FAIL", ex.GetType().Name + ": " + ex.Message, 0);
                return 1;
            }
        }

        private static bool IsValueFlag(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "hold": case "render": case "seconds": case "minutes": case "pages": case "datatype": case "older-than-minutes": return true;
                default: return false;
            }
        }

        private static int Usage()
        {
            Console.Error.WriteLine(
@"SpoolProbe (Spike, kein Produktivcode)
  whoami [--log]                     Sitzung, Benutzer, OS, .NET, Outlook-Registrierung
  status                             Zustand der Spike-Warteschlangen
  list                               Auftraege der Halte-Warteschlange
  watch [--seconds N]                Aenderungsbenachrichtigungen beobachten (H1)
  read <jobId> <ziel.xps>            eigenen Auftrag per ReadPrinter lesen (H2)
  inspect <datei.xps> [marker]       XPS pruefen (ZIP, FixedPages, Marker)
  render <quelle.xps> <ziel.pdf> [--datatype XPS_PASS] [--with-pages]   (H4)
  delete <jobId>                     eigenen Auftrag loeschen (H5)
  submit <anzahl> [--pages N]        Testauftraege mit Marker drucken
  process [--minutes N] [--probe-foreign] [--datatype X] [--with-pages] (H6/H7)
  probe-foreign <jobId> [--try-delete]   fremden Auftrag lesen/loeschen versuchen (H3)
  squat-ns <SID> [--seconds N]       privaten Namespace mit fremder SID anlegen versuchen
  owner <pfad>                       Besitzer und SDDL einer Datei (H9)
  purge [--older-than-minutes N]     ALLE Auftraege der Halte-Warteschlange aelter als N Minuten loeschen (F7)
  cleanup                            eigene Spike-Temp-Dateien loeschen
Optionen: --hold ""Name"" --render ""Name""");
            return 2;
        }

        private static void Need(List<string> pos, int n)
        {
            if (pos.Count < n) throw new ArgumentException("Zu wenige Argumente fuer '" + pos[0] + "'.");
        }

        private static string Flag(Dictionary<string, string> f, string name, string def)
        {
            string v;
            return f.TryGetValue(name, out v) ? v : def;
        }

        private static int IntFlag(Dictionary<string, string> f, string name, int def)
        {
            string v;
            return f.TryGetValue(name, out v) ? int.Parse(v) : def;
        }

        // ------------------------------------------------------------------ Befehle

        private static int CmdWhoAmI(bool log)
        {
            var id = WindowsIdentity.GetCurrent();
            bool elevated = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            var nt = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            string os = string.Format("{0} {1} Build {2}.{3} ({4})",
                RegStr(nt, "ProductName"), RegStr(nt, "DisplayVersion"), RegStr(nt, "CurrentBuild"),
                RegStr(nt, "UBR"), RegStr(nt, "InstallationType"));
            var ndp = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full");
            string clr = "Release=" + RegStr(ndp, "Release");
            string arch = "OS-Arch=" + Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")
                          + " 64BitProcess=" + Environment.Is64BitProcess;
            string outlook = DescribeOutlook();
            string info = string.Format(
                "User={0} SID={1} Session={2} SessionName={3} Client={4} Elevated={5} | {6} | {7} | {8} | {9}",
                id.Name, id.User, Process.GetCurrentProcess().SessionId,
                Environment.GetEnvironmentVariable("SESSIONNAME"), Environment.GetEnvironmentVariable("CLIENTNAME"),
                elevated, os, clr, arch, outlook);
            Console.WriteLine(info);
            if (log) Log("whoami", "", "", "", "OK", info, 0);
            return 0;
        }

        private static string DescribeOutlook()
        {
            var sb = new StringBuilder();
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (var root = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, view))
                    {
                        string clsid = RegStr(root.OpenSubKey(@"Outlook.Application\CLSID"), "");
                        string server = clsid.Length > 0 ? RegStr(root.OpenSubKey(@"CLSID\" + clsid + @"\LocalServer32"), "") : "";
                        sb.Append("Outlook[" + view + "] CLSID=" + clsid + " LocalServer32=" + server + "; ");
                    }
                }
                catch (Exception ex) { sb.Append("Outlook[" + view + "] Fehler " + ex.Message + "; "); }
            }
            sb.Append("UseNewOutlook=" + RegStr(Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Office\16.0\Outlook\Preferences"), "UseNewOutlook"));
            return sb.ToString();
        }

        private static string RegStr(RegistryKey key, string name)
        {
            if (key == null) return "";
            object v = key.GetValue(name);
            return v == null ? "" : v.ToString();
        }

        private static int CmdStatus()
        {
            foreach (string q in new[] { _hold, _render })
            {
                IntPtr h;
                if (!Native.OpenPrinter(q, out h, IntPtr.Zero))
                {
                    Console.WriteLine("[" + q + "] nicht vorhanden/nicht zugreifbar: " + Native.Error("OpenPrinter").Message);
                    continue;
                }
                try
                {
                    var pi = GetPrinterInfo2(h);
                    bool paused = (pi.Status & Native.PRINTER_STATUS_PAUSED) != 0;
                    string line = string.Format("[{0}] Treiber={1} Port={2} Datentyp={3} Status=0x{4:X} Angehalten={5} Auftraege={6} Attribute=0x{7:X}",
                        q, pi.pDriverName, pi.pPortName, pi.pDatatype, pi.Status, paused, pi.cJobs, pi.Attributes);
                    Console.WriteLine(line);
                    Log("status", "", "", "", "OK", line, 0);
                }
                finally { Native.ClosePrinter(h); }
            }
            return 0;
        }

        private static int CmdList()
        {
            var jobs = EnumJobs(_hold);
            Console.WriteLine("{0,-6} {1,-20} {2,-40} {3,6} {4,10} {5,-20} {6}", "Id", "Besitzer", "Status", "Seiten", "Bytes", "Eingang (UTC)", "Dokument");
            foreach (var j in jobs)
            {
                Console.WriteLine("{0,-6} {1,-20} {2,-40} {3,6} {4,10} {5,-20} {6}",
                    j.Id, j.User, JobInfo.DecodeStatus(j.Status), j.TotalPages, j.Size,
                    j.SubmittedUtc.ToString("yyyy-MM-dd HH:mm:ss"), j.Document);
                Log("list", j.Id.ToString(), j.Document, j.User, "OK", JobInfo.DecodeStatus(j.Status) + " Datentyp=" + j.Datatype + " Maschine=" + j.Machine, 0);
            }
            Console.WriteLine(jobs.Count + " Auftrag/Auftraege.");
            return 0;
        }

        private static int CmdWatch(int seconds)
        {
            RunWatchLoop(seconds, delegate(string source)
            {
                var jobs = EnumJobs(_hold);
                var sb = new StringBuilder();
                foreach (var j in jobs) sb.Append(j.Id + ":" + j.User + ":" + JobInfo.DecodeStatus(j.Status) + "; ");
                if (source != "poll" || jobs.Count > 0)
                    Log("watch", "", "", "", source, jobs.Count + " Auftraege " + sb, 0);
            });
            return 0;
        }

        private static int CmdRead(uint jobId, string target)
        {
            var sw = Stopwatch.StartNew();
            byte[] data = ReadJob(_hold, jobId);
            File.WriteAllBytes(target, data);
            Log("read", jobId.ToString(), "", "", "OK", data.Length + " Bytes, Anfang=" + Magic(data) + ", SHA256=" + Sha(data), sw.ElapsedMilliseconds);
            return 0;
        }

        private static int CmdInspect(string path, string marker)
        {
            byte[] data = File.ReadAllBytes(path);
            string r = InspectXps(data, marker);
            Log("inspect", "", marker ?? "", "", "OK", r, 0);
            return 0;
        }

        private static int CmdRender(string xpsPath, string pdfPath, string datatype, bool withPages)
        {
            byte[] data = File.ReadAllBytes(xpsPath);
            var sw = Stopwatch.StartNew();
            string result = RenderToPdf(data, Path.GetFullPath(pdfPath), Path.GetFileNameWithoutExtension(pdfPath), datatype, withPages);
            Log("render", "", "", "", "OK", result, sw.ElapsedMilliseconds);
            return 0;
        }

        private static int CmdDelete(uint jobId)
        {
            DeleteJob(_hold, jobId);
            Log("delete", jobId.ToString(), "", "", "OK", "geloescht", 0);
            return 0;
        }

        private static int CmdSubmit(int count, int pages)
        {
            string user = Environment.UserName;
            int session = Process.GetCurrentProcess().SessionId;
            using (var font = new Font("Arial", 14f))
            {
                for (int i = 1; i <= count; i++)
                {
                    string marker = "PTOSPIKE-" + user + "-S" + session + "-" + i.ToString("D3") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    var sw = Stopwatch.StartNew();
                    using (var doc = new PrintDocument())
                    {
                        doc.PrinterSettings.PrinterName = _hold;
                        if (!doc.PrinterSettings.IsValid) throw new InvalidOperationException("Drucker '" + _hold + "' ungueltig.");
                        doc.DocumentName = marker;
                        doc.PrintController = new StandardPrintController();
                        int page = 0;
                        string m = marker;
                        doc.PrintPage += delegate(object s, PrintPageEventArgs e)
                        {
                            page++;
                            e.Graphics.DrawString(m, font, Brushes.Black, 50, 50);
                            e.Graphics.DrawString("Seite " + page + " von " + pages + " ÄÖÜäöüß €",
                                font, Brushes.Black, 50, 90);
                            e.HasMorePages = page < pages;
                        };
                        doc.Print();
                    }
                    Log("submit", "", marker, user, "OK", pages + " Seite(n)", sw.ElapsedMilliseconds);
                }
            }
            return 0;
        }

        private static int CmdProcess(int minutes, bool probeForeign, string datatype, bool withPages)
        {
            string me = Environment.UserName;
            IntPtr ns = OpenOrCreateUserNamespace(WindowsIdentity.GetCurrent().User);
            Log("process", "", "", me, ns == IntPtr.Zero ? "WARN" : "OK",
                ns == IntPtr.Zero ? "privater Namespace nicht verfuegbar, Verarbeitung ohne Sitzungs-Sperre" : "privater Namespace bereit", 0);

            var handled = new Dictionary<string, IntPtr>();
            var probed = new HashSet<string>();
            bool warnedNotPaused = false;
            int ok = 0, failed = 0, claimedElsewhere = 0;

            RunWatchLoop(minutes * 60, delegate(string source)
            {
                if (!IsPaused(_hold) && !warnedNotPaused)
                {
                    warnedNotPaused = true;
                    Log("process", "", "", me, "WARN", "Halte-Warteschlange ist NICHT angehalten", 0);
                }
                foreach (var job in EnumJobs(_hold))
                {
                    if (handled.ContainsKey(job.Key)) continue;
                    bool mine = string.Equals(job.User, me, StringComparison.OrdinalIgnoreCase);
                    if (!mine)
                    {
                        if (probeForeign && probed.Add(job.Key)) ProbeForeign(job.Id, false);
                        continue;
                    }
                    if ((job.Status & (0x8u /*SPOOLING*/ | 0x4u /*DELETING*/)) != 0) continue;

                    IntPtr claim = ClaimJob(ns, job.Key);
                    if (ns != IntPtr.Zero && claim == IntPtr.Zero)
                    {
                        handled[job.Key] = IntPtr.Zero;
                        claimedElsewhere++;
                        Log("process", job.Id.ToString(), job.Document, job.User, "SKIP", "bereits von anderer Sitzung beansprucht", 0);
                        continue;
                    }
                    handled[job.Key] = claim;
                    if (ProcessOne(job, datatype, withPages)) ok++; else failed++;
                }
            });
            foreach (var h in handled.Values) if (h != IntPtr.Zero) Native.CloseHandle(h);
            Log("process", "", "", me, "SUMMARY", "ok=" + ok + " fehler=" + failed + " andere_sitzung=" + claimedElsewhere, 0);
            return failed == 0 ? 0 : 1;
        }

        private static bool ProcessOne(JobInfo job, string datatype, bool withPages)
        {
            var sw = Stopwatch.StartNew();
            string stage = "read";
            try
            {
                byte[] xps = ReadJob(_hold, job.Id);
                long tRead = sw.ElapsedMilliseconds;
                stage = "inspect";
                string inspect = InspectXps(xps, job.Document.StartsWith("PTOSPIKE-") ? job.Document : null);
                stage = "render";
                string dir = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                string pdf = Path.Combine(dir, SafeName(job.Document) + ".pdf");
                string render = RenderToPdf(xps, pdf, job.Document, datatype, withPages);
                long tRender = sw.ElapsedMilliseconds;
                stage = "delete";
                DeleteJob(_hold, job.Id);
                Log("process", job.Id.ToString(), job.Document, job.User, "OK",
                    "XPS " + xps.Length + " B (" + tRead + " ms) | " + inspect + " | " + render + " (" + (tRender - tRead) + " ms)",
                    sw.ElapsedMilliseconds);
                return true;
            }
            catch (Exception ex)
            {
                Log("process", job.Id.ToString(), job.Document, job.User, "FAIL", "Schritt " + stage + ": " + ex.Message, sw.ElapsedMilliseconds);
                return false;
            }
        }

        private static int CmdProbeForeign(uint jobId, bool tryDelete)
        {
            return ProbeForeign(jobId, tryDelete) ? 0 : 1;
        }

        /// <summary>Gibt true zurueck, wenn der Zugriff wie erwartet VERWEIGERT wurde.</summary>
        private static bool ProbeForeign(uint jobId, bool tryDelete)
        {
            bool denied = true;
            IntPtr h;
            if (!Native.OpenPrinter(_hold + ",Job " + jobId, out h, IntPtr.Zero))
            {
                Log("probe-foreign", jobId.ToString(), "", "", "DENIED", "OpenPrinter(Job): " + Native.Error("OpenPrinter").Message, 0);
            }
            else
            {
                try
                {
                    var buf = new byte[4096];
                    uint read;
                    if (Native.ReadPrinter(h, buf, (uint)buf.Length, out read) && read > 0)
                    {
                        denied = false;
                        Log("probe-foreign", jobId.ToString(), "", "", "!!! LESEN MOEGLICH !!!", read + " Bytes gelesen, Anfang=" + Magic(buf), 0);
                    }
                    else
                    {
                        Log("probe-foreign", jobId.ToString(), "", "", "DENIED", "OpenPrinter ok, ReadPrinter: " + Native.Error("ReadPrinter").Message + " read=" + read, 0);
                    }
                }
                finally { Native.ClosePrinter(h); }
            }
            if (tryDelete)
            {
                try
                {
                    DeleteJob(_hold, jobId);
                    denied = false;
                    Log("probe-foreign", jobId.ToString(), "", "", "!!! LOESCHEN MOEGLICH !!!", "fremder Auftrag geloescht", 0);
                }
                catch (Win32Exception ex)
                {
                    Log("probe-foreign", jobId.ToString(), "", "", "DENIED", "SetJob(DELETE): " + ex.Message, 0);
                }
            }
            return denied;
        }

        private static int CmdSquatNamespace(string sid, int seconds)
        {
            IntPtr ns = OpenOrCreateUserNamespace(new SecurityIdentifier(sid));
            Log("squat-ns", "", "", "", ns == IntPtr.Zero ? "DENIED" : "!!! ANGELEGT/GEOEFFNET !!!", "Namespace mit SID " + sid, 0);
            if (ns != IntPtr.Zero)
            {
                Console.WriteLine("Halte Namespace " + seconds + " s offen ...");
                Thread.Sleep(seconds * 1000);
            }
            return 0;
        }

        private static int CmdOwner(string path)
        {
            var sec = File.GetAccessControl(path);
            string owner;
            try { owner = sec.GetOwner(typeof(NTAccount)).ToString(); }
            catch (IdentityNotMappedException) { owner = sec.GetOwner(typeof(SecurityIdentifier)).ToString(); }
            string info = "Besitzer=" + owner + " Groesse=" + new FileInfo(path).Length + " SDDL=" +
                          sec.GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Access);
            Log("owner", "", path, "", "OK", info, 0);
            return 0;
        }

        private static int CmdPurge(int olderThanMinutes)
        {
            var id = WindowsIdentity.GetCurrent();
            Log("purge", "", "", id.Name, "START", "aelter als " + olderThanMinutes + " min, Token-SIDs: " + DescribeGroups(id), 0);
            DateTime limit = DateTime.UtcNow.AddMinutes(-olderThanMinutes);
            int deleted = 0, failed = 0;
            foreach (var j in EnumJobs(_hold))
            {
                if (j.SubmittedUtc == DateTime.MinValue || j.SubmittedUtc > limit) continue;
                try
                {
                    DeleteJob(_hold, j.Id);
                    deleted++;
                    Log("purge", j.Id.ToString(), "", j.User, "OK", "geloescht, Eingang " + j.SubmittedUtc.ToString("o"), 0);
                }
                catch (Win32Exception ex)
                {
                    failed++;
                    Log("purge", j.Id.ToString(), "", j.User, "FAIL", ex.Message, 0);
                }
            }
            Log("purge", "", "", id.Name, "SUMMARY", "geloescht=" + deleted + " fehler=" + failed, 0);
            return failed == 0 ? 0 : 1;
        }

        private static string DescribeGroups(WindowsIdentity id)
        {
            var sb = new StringBuilder();
            foreach (var g in id.Groups)
            {
                string v = g.Value;
                if (v.StartsWith("S-1-5-87-") || v.StartsWith("S-1-5-80-") || v == "S-1-5-19") sb.Append(v + " ");
            }
            return sb.Length == 0 ? "(keine Dienst-/Task-SID)" : sb.ToString().Trim();
        }

        private static int CmdCleanup()
        {
            if (Directory.Exists(TempRoot)) Directory.Delete(TempRoot, true);
            Log("cleanup", "", "", "", "OK", TempRoot + " entfernt", 0);
            return 0;
        }

        // ------------------------------------------------------------------ Spooler

        private static IntPtr OpenQueue(string name)
        {
            IntPtr h;
            if (!Native.OpenPrinter(name, out h, IntPtr.Zero)) throw Native.Error("OpenPrinter('" + name + "')");
            return h;
        }

        private static Native.PRINTER_INFO_2 GetPrinterInfo2(IntPtr h)
        {
            uint needed;
            Native.GetPrinter(h, 2, IntPtr.Zero, 0, out needed);
            if (needed == 0) throw Native.Error("GetPrinter(2)");
            IntPtr buf = Marshal.AllocHGlobal((int)needed);
            try
            {
                if (!Native.GetPrinter(h, 2, buf, needed, out needed)) throw Native.Error("GetPrinter(2)");
                return (Native.PRINTER_INFO_2)Marshal.PtrToStructure(buf, typeof(Native.PRINTER_INFO_2));
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        private static bool IsPaused(string queue)
        {
            IntPtr h = OpenQueue(queue);
            try { return (GetPrinterInfo2(h).Status & Native.PRINTER_STATUS_PAUSED) != 0; }
            finally { Native.ClosePrinter(h); }
        }

        private static List<JobInfo> EnumJobs(string queue)
        {
            var result = new List<JobInfo>();
            IntPtr h = OpenQueue(queue);
            try
            {
                uint needed, returned;
                if (!Native.EnumJobs(h, 0, 10000, 2, IntPtr.Zero, 0, out needed, out returned))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != Native.ERROR_INSUFFICIENT_BUFFER) throw new Win32Exception(err, "EnumJobs fehlgeschlagen: Win32 " + err);
                }
                if (needed == 0) return result;
                IntPtr buf = Marshal.AllocHGlobal((int)needed);
                try
                {
                    if (!Native.EnumJobs(h, 0, 10000, 2, buf, needed, out needed, out returned)) throw Native.Error("EnumJobs");
                    int size = Marshal.SizeOf(typeof(Native.JOB_INFO_2));
                    for (int i = 0; i < returned; i++)
                    {
                        var ji = (Native.JOB_INFO_2)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + (long)i * size), typeof(Native.JOB_INFO_2));
                        var st = ji.Submitted;
                        DateTime submitted;
                        try { submitted = new DateTime(st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond, st.wMilliseconds, DateTimeKind.Utc); }
                        catch (ArgumentOutOfRangeException) { submitted = DateTime.MinValue; }
                        result.Add(new JobInfo
                        {
                            Id = ji.JobId, User = ji.pUserName ?? "", Machine = ji.pMachineName ?? "",
                            Document = ji.pDocument ?? "", Datatype = ji.pDatatype ?? "", Status = ji.Status,
                            TotalPages = ji.TotalPages, Size = ji.Size, SubmittedUtc = submitted
                        });
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            finally { Native.ClosePrinter(h); }
            return result;
        }

        private static byte[] ReadJob(string queue, uint jobId)
        {
            IntPtr h;
            if (!Native.OpenPrinter(queue + ",Job " + jobId, out h, IntPtr.Zero)) throw Native.Error("OpenPrinter(Job " + jobId + ")");
            try
            {
                var ms = new MemoryStream();
                var buf = new byte[64 * 1024];
                while (true)
                {
                    uint read;
                    if (!Native.ReadPrinter(h, buf, (uint)buf.Length, out read)) throw Native.Error("ReadPrinter");
                    if (read == 0) break;
                    ms.Write(buf, 0, (int)read);
                    if (ms.Length > MaxJobBytes) throw new InvalidDataException("Auftrag groesser als " + MaxJobBytes + " Bytes");
                }
                return ms.ToArray();
            }
            finally { Native.ClosePrinter(h); }
        }

        private static string RenderToPdf(byte[] xps, string pdfPath, string docName, string datatype, bool withPages)
        {
            if (File.Exists(pdfPath)) throw new IOException("Zieldatei existiert bereits: " + pdfPath);
            IntPtr h = OpenQueue(_render);
            int jobId;
            try
            {
                var di = new Native.DOC_INFO_1 { pDocName = docName, pOutputFile = pdfPath, pDatatype = datatype == "-" ? null : datatype };
                jobId = Native.StartDocPrinter(h, 1, di);
                if (jobId == 0) throw Native.Error("StartDocPrinter(" + datatype + ")");
                if (withPages && !Native.StartPagePrinter(h)) throw Native.Error("StartPagePrinter");
                var chunk = new byte[64 * 1024];
                int offset = 0;
                while (offset < xps.Length)
                {
                    int n = Math.Min(chunk.Length, xps.Length - offset);
                    Buffer.BlockCopy(xps, offset, chunk, 0, n);
                    uint written;
                    if (!Native.WritePrinter(h, chunk, (uint)n, out written)) throw Native.Error("WritePrinter");
                    if (written == 0) throw new IOException("WritePrinter schrieb 0 Bytes");
                    offset += (int)written;
                }
                if (withPages && !Native.EndPagePrinter(h)) throw Native.Error("EndPagePrinter");
                if (!Native.EndDocPrinter(h)) throw Native.Error("EndDocPrinter");
            }
            finally { Native.ClosePrinter(h); }

            // Warten, bis der Render-Auftrag verschwunden ist und die Datei stabil vorliegt.
            var deadline = DateTime.UtcNow.AddSeconds(120);
            string lastStatus = "";
            while (DateTime.UtcNow < deadline)
            {
                JobInfo mine = null;
                foreach (var j in EnumJobs(_render)) if (j.Id == jobId) mine = j;
                if (mine != null)
                {
                    lastStatus = JobInfo.DecodeStatus(mine.Status);
                    if ((mine.Status & 0x2u /*ERROR*/) != 0) throw new IOException("Render-Auftrag " + jobId + " im Fehlerzustand: " + lastStatus);
                }
                else if (File.Exists(pdfPath))
                {
                    long len1 = new FileInfo(pdfPath).Length;
                    Thread.Sleep(300);
                    long len2 = new FileInfo(pdfPath).Length;
                    if (len1 == len2 && len2 > 0) break;
                }
                Thread.Sleep(200);
            }
            if (!File.Exists(pdfPath)) throw new IOException("Keine PDF nach 120 s (Render-Job " + jobId + ", letzter Status " + lastStatus + ")");

            byte[] head = new byte[1024];
            int got;
            using (var fs = File.OpenRead(pdfPath)) got = fs.Read(head, 0, head.Length);
            string headText = Encoding.ASCII.GetString(head, 0, got);
            int idx = headText.IndexOf("%PDF-", StringComparison.Ordinal);
            string owner;
            try { owner = File.GetAccessControl(pdfPath).GetOwner(typeof(NTAccount)).ToString(); }
            catch (Exception ex) { owner = "?(" + ex.Message + ")"; }
            return "PDF " + (idx >= 0 ? headText.Substring(idx, Math.Min(8, headText.Length - idx)) : "OHNE %PDF-!")
                   + " " + new FileInfo(pdfPath).Length + " B, Besitzer=" + owner + ", RenderJob=" + jobId + ", Pfad=" + pdfPath;
        }

        private static void DeleteJob(string queue, uint jobId)
        {
            IntPtr h = OpenQueue(queue);
            try
            {
                if (!Native.SetJob(h, jobId, 0, IntPtr.Zero, Native.JOB_CONTROL_DELETE)) throw Native.Error("SetJob(DELETE, " + jobId + ")");
            }
            finally { Native.ClosePrinter(h); }
        }

        private static void RunWatchLoop(int seconds, Action<string> onTick)
        {
            IntPtr hPrinter = OpenQueue(_hold);
            IntPtr hChange = Native.FindFirstPrinterChangeNotification(hPrinter, Native.PRINTER_CHANGE_JOB, 0, IntPtr.Zero);
            bool notify = hChange != Native.INVALID_HANDLE_VALUE && hChange != IntPtr.Zero;
            Log("watch", "", "", "", notify ? "OK" : "WARN",
                notify ? "Aenderungsbenachrichtigung aktiv" : "Benachrichtigung NICHT verfuegbar: " + Native.Error("FindFirstPrinterChangeNotification").Message + " -> nur Polling", 0);
            try
            {
                var deadline = DateTime.UtcNow.AddSeconds(seconds);
                onTick("start");
                while (DateTime.UtcNow < deadline)
                {
                    if (notify)
                    {
                        uint w = Native.WaitForSingleObject(hChange, 5000);
                        if (w == Native.WAIT_OBJECT_0)
                        {
                            uint change;
                            if (!Native.FindNextPrinterChangeNotification(hChange, out change, IntPtr.Zero, IntPtr.Zero))
                                Log("watch", "", "", "", "WARN", Native.Error("FindNextPrinterChangeNotification").Message, 0);
                            onTick("notify-0x" + change.ToString("X"));
                        }
                        else onTick("poll");
                    }
                    else
                    {
                        Thread.Sleep(2000);
                        onTick("poll");
                    }
                }
            }
            finally
            {
                if (notify) Native.FindClosePrinterChangeNotification(hChange);
                Native.ClosePrinter(hPrinter);
            }
        }

        // ------------------------------------------------------------------ Sitzungs-Sperre

        private static IntPtr OpenOrCreateUserNamespace(SecurityIdentifier sid)
        {
            IntPtr boundary = Native.CreateBoundaryDescriptor("PTO-Spike-Boundary", 0);
            if (boundary == IntPtr.Zero) { Log("namespace", "", "", "", "FAIL", Native.Error("CreateBoundaryDescriptor").Message, 0); return IntPtr.Zero; }
            var bytes = new byte[sid.BinaryLength];
            sid.GetBinaryForm(bytes, 0);
            IntPtr pSid = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, pSid, bytes.Length);
            // Boundary-Deskriptor und SID werden fuer die Prozesslaufzeit bewusst nicht freigegeben (Spike).
            if (!Native.AddSIDToBoundaryDescriptor(ref boundary, pSid)) { Log("namespace", "", "", "", "FAIL", Native.Error("AddSIDToBoundaryDescriptor").Message, 0); return IntPtr.Zero; }

            IntPtr ns = Native.CreatePrivateNamespace(IntPtr.Zero, boundary, "PTO-Spike");
            if (ns != IntPtr.Zero) { Log("namespace", "", "", "", "OK", "angelegt fuer " + sid, 0); return ns; }
            int err = Marshal.GetLastWin32Error();
            ns = Native.OpenPrivateNamespace(boundary, "PTO-Spike");
            if (ns != IntPtr.Zero) { Log("namespace", "", "", "", "OK", "geoeffnet (existierte, Create-Fehler " + err + ") fuer " + sid, 0); return ns; }
            Log("namespace", "", "", "", "FAIL", "Create-Fehler " + err + ", " + Native.Error("OpenPrivateNamespace").Message, 0);
            return IntPtr.Zero;
        }

        private static IntPtr ClaimJob(IntPtr ns, string jobKey)
        {
            if (ns == IntPtr.Zero) return IntPtr.Zero;
            IntPtr m = Native.CreateMutex(IntPtr.Zero, true, "PTO-Spike\\Job-" + jobKey);
            int err = Marshal.GetLastWin32Error();
            if (m == IntPtr.Zero) { Log("claim", "", jobKey, "", "FAIL", Native.Error("CreateMutex").Message, 0); return IntPtr.Zero; }
            if (err == Native.ERROR_ALREADY_EXISTS) { Native.CloseHandle(m); return IntPtr.Zero; }
            return m;
        }

        // ------------------------------------------------------------------ Hilfen

        private static string InspectXps(byte[] data, string marker)
        {
            if (data.Length < 4 || data[0] != (byte)'P' || data[1] != (byte)'K')
                return "KEIN ZIP/XPS (Anfang=" + Magic(data) + ")";
            int pages = 0;
            bool found = false;
            var parts = new List<string>();
            using (var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read))
            {
                foreach (var e in zip.Entries)
                {
                    if (parts.Count < 6) parts.Add(e.FullName);
                    if (!e.FullName.EndsWith(".fpage", StringComparison.OrdinalIgnoreCase)) continue;
                    pages++;
                    if (marker == null || found) continue;
                    using (var r = new StreamReader(e.Open(), Encoding.UTF8))
                        if (r.ReadToEnd().IndexOf(marker, StringComparison.Ordinal) >= 0) found = true;
                }
            }
            return "XPS ok, FixedPages=" + pages + (marker == null ? "" : ", Marker im Inhalt=" + (found ? "JA" : "NEIN"))
                   + ", Teile=" + string.Join(",", parts.ToArray());
        }

        private static string Magic(byte[] data)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Math.Min(8, data.Length); i++) sb.Append(data[i].ToString("X2"));
            return sb.ToString();
        }

        private static string Sha(byte[] data)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").Substring(0, 16);
        }

        private static string SafeName(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s)
                sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            string r = sb.ToString();
            if (r.Length == 0) r = "Dokument";
            return r.Length > 60 ? r.Substring(0, 60) : r;
        }

        private static readonly object LogLock = new object();

        private static void Log(string cmd, string jobId, string doc, string owner, string result, string detail, long ms)
        {
            string line = string.Join(";", new[]
            {
                DateTime.UtcNow.ToString("o"), Csv(Environment.MachineName), Csv(Environment.UserName),
                Process.GetCurrentProcess().SessionId.ToString(), Csv(cmd), Csv(jobId), Csv(doc), Csv(owner),
                Csv(result), ms.ToString(), Csv(detail)
            });
            lock (LogLock)
            {
                Console.WriteLine(result + " | " + cmd + " | Job " + jobId + " | " + doc + " | " + detail + (ms > 0 ? " | " + ms + " ms" : ""));
                try
                {
                    Directory.CreateDirectory(LogDir);
                    string file = Path.Combine(LogDir, "spike-log.csv");
                    if (!File.Exists(file))
                        File.AppendAllText(file, "utc;machine;user;session;command;job;document;owner;result;ms;detail\r\n", Encoding.UTF8);
                    File.AppendAllText(file, line + "\r\n", Encoding.UTF8);
                }
                catch (IOException) { /* Log-Fehler im Spike ignorieren */ }
            }
        }

        private static string Csv(string s)
        {
            if (s == null) return "";
            return "\"" + s.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
        }
    }
}
