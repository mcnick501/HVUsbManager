// HV USB Manager v1.0.1 — USB συσκευές σε Hyper-V VMs
// Copyright (c) 2026 Nikolaos Makrygennis — MIT + Commons Clause (see LICENSE)
//
//  • USB δίσκοι / sticks  -> Disk passthrough (offline στον host, SCSI δίσκος στο VM)
//  • Όλες οι άλλες USB    -> USB/IP μέσω usbipd-win (TCP 3240)
//  • Μόνιμες αναθέσεις δίσκων (με βάση UniqueId/Serial) + επαναφορά στην εκκίνηση (SYSTEM task)
//  • Εκκίνηση με τα Windows στο tray, αυτόματη επανασύνδεση όταν ξαναμπεί δίσκος

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using static HVUsb.Lang;

[assembly: AssemblyTitle("HV USB Manager")]
[assembly: AssemblyProduct("HV USB Manager")]
[assembly: AssemblyCompany("Nikolaos Makrygennis")]
[assembly: AssemblyCopyright("© 2026 Nikolaos Makrygennis · MIT + Commons Clause")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

namespace HVUsb
{
    // ============================================================ Models
    class DiskInfo
    {
        public int Number = -1; public string Name, Serial, UniqueId, VM, Key, Saved;
        public long Size; public bool Offline, IsSystem, Missing, Removable;
    }

    class UsbDev
    {
        public string BusId, VidPid, Desc, Client, Guid; public bool Shared, Storage;
        public bool Connected { get { return !string.IsNullOrEmpty(BusId); } }
    }

    class VmInfo
    {
        public string Name, State; public List<string> IPs = new List<string>();
        public override string ToString()
        {
            string s;
            switch (State)
            {
                case "Running": return Name;
                case "Off": s = T("σβηστό"); break;
                case "Saved": s = T("αποθηκευμένο"); break;
                case "Paused": s = T("σε παύση"); break;
                default: s = State; break;
            }
            return Name + "   (" + s + ")";
        }
    }

    public class Assignment
    {
        public string Key, UniqueId, Serial, Name, VM, Since;
        public long Size;
        public int? LastNumber;
    }

    public class Config
    {
        public bool AutoReattach = true, StartVms = true, CloseToTray = true;
        public string LastRestore, Language;
        public List<Assignment> Disks = new List<Assignment>();
    }

    public class RestoreItem { public string Key, Result, Msg; public int? Number; }

    class Snapshot
    {
        public List<VmInfo> VMs = new List<VmInfo>();
        public List<DiskInfo> Disks = new List<DiskInfo>();
        public bool LogonTask, BootTask;
    }

    // ============================================================ Config store (ProgramData)
    static class Store
    {
        public static string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "HVUsbManager");
        public static string ConfigPath { get { return Path.Combine(Dir, "config.json"); } }
        public static string LogPath { get { return Path.Combine(Dir, "restore.log"); } }
        static readonly JavaScriptSerializer J = new JavaScriptSerializer();

        public static Config Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var c = J.Deserialize<Config>(File.ReadAllText(ConfigPath, Encoding.UTF8));
                    if (c != null) { if (c.Disks == null) c.Disks = new List<Assignment>(); return c; }
                }
            }
            catch { }
            return new Config();
        }

        // f επιστρέφει true αν άλλαξε κάτι -> αποθήκευση
        public static Config Update(Func<Config, bool> f)
        {
            Directory.CreateDirectory(Dir);
            FileStream lk = null;
            for (int i = 0; i < 100 && lk == null; i++)
            {
                try { lk = new FileStream(Path.Combine(Dir, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) { Thread.Sleep(100); }
            }
            try
            {
                var c = Load();
                if (f(c))
                {
                    var tmp = ConfigPath + ".tmp";
                    File.WriteAllText(tmp, J.Serialize(c), Encoding.UTF8);
                    if (File.Exists(ConfigPath)) File.Delete(ConfigPath);
                    File.Move(tmp, ConfigPath);
                }
                return c;
            }
            finally { if (lk != null) lk.Dispose(); }
        }

        public static void FileLog(string line)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var fi = new FileInfo(LogPath);
                if (fi.Exists && fi.Length > 1000000) File.Delete(LogPath);
                File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        public static string KeyOf(string uniqueId, string serial, long size)
        {
            if (!string.IsNullOrEmpty(uniqueId)) return "U:" + uniqueId.Trim();
            return "S:" + (serial ?? "").Trim() + "|" + size;
        }
    }

    // ============================================================ Backend
    static class Backend
    {
        public static bool Demo;
        public const string TaskPath = "\\HVUsbManager\\";
        public const string OldTaskPath = "\\ipfix\\"; // προ-δημόσιες εκδόσεις (φάκελος ipfix)
        public const string LogonTaskName = "HVUsbManager Logon";
        public const string BootTaskName = "HVUsbManager Restore";
        static readonly JavaScriptSerializer J = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static string Q(string s) { return "'" + (s ?? "").Replace("'", "''") + "'"; }

        public static string Exec(string file, string args, Dictionary<string, string> env = null)
        {
            var psi = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            if (env != null) foreach (var kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;
            using (var p = Process.Start(psi))
            {
                var err = p.StandardError.ReadToEndAsync();
                string o = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                string e = err.Result;
                if (p.ExitCode != 0) throw new Exception((e + Environment.NewLine + o).Trim());
                return o;
            }
        }

        public static string PS(string script, Dictionary<string, string> env = null)
        {
            string full =
                "[Console]::OutputEncoding=[Text.Encoding]::UTF8;$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue';" +
                "try{\n" + script + "\n}catch{[Console]::Error.WriteLine($_.Exception.Message);exit 1}";
            string enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(full));
            try { return (Exec("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + enc, env)); }
            catch (Exception ex) { throw new Exception(MapCodes(ex.Message)); }
        }

        // Κωδικοί μηνυμάτων από τα PowerShell scripts -> κείμενο στη γλώσσα του χρήστη
        public static string MapCodes(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.Contains("M:")) return text;
            return Regex.Replace(text, @"M:([A-Z_]+)(?:\|([^\r\n""]*))?", m =>
            {
                string a = m.Groups[2].Success ? m.Groups[2].Value : "";
                switch (m.Groups[1].Value)
                {
                    case "SYSDISK": return T("Ο δίσκος είναι δίσκος συστήματος του host.");
                    case "REMOVABLE": return T("Τα Windows δεν επιτρέπουν passthrough σε αφαιρούμενα USB sticks. Μοιράσου το μέσω USB/IP.");
                    case "NOINSTALLER": return T("Δεν βρέθηκε installer του usbip-win2 στο GitHub");
                    case "GUEST_INSTALLING": return F("Εγκατάσταση usbip-win2 στο VM: {0}", a);
                    case "GUEST_INSTALLED": return T("Εγκαταστάθηκε το usbip-win2 στο VM");
                    case "GUEST_INSTALL_FAIL": return F("Η εγκατάσταση στο VM απέτυχε ({0})", a);
                    case "GUEST_ATTACHED": return T("Η συσκευή συνδέθηκε στο VM και θα ξανασυνδέεται σε κάθε εκκίνηση");
                    case "GUEST_ATTACH_FAIL": return F("Η σύνδεση στο VM απέτυχε: {0}", a);
                    case "NOSCSI": return T("Το VM δεν έχει SCSI controller. Σβήσε το μία φορά για να προστεθεί αυτόματα.");
                    case "USBIPD_STARTED": return T("Ξεκίνησε το usbipd service");
                    case "MISSING": return T("Ο δίσκος δεν είναι συνδεδεμένος στον host");
                    case "NOVM": return F("Δεν υπάρχει VM με όνομα {0}", a);
                    case "CLEANUP": return F("Καθάρισμα: {0}", a);
                    case "ALREADY": return F("Ήδη στο {0}", a);
                    case "ATTACHED": return F("Συνδέθηκε στο {0}", a);
                    case "VMSTARTED": return F("Ξεκίνησε το VM {0}", a);
                    case "FW_EXISTS": return F("Το rule υπάρχει ήδη: {0}", a);
                    case "FW_CREATED": return F("Δημιουργήθηκε rule: {0}", a);
                    case "FW_OTHER": return F("Υπάρχει κι άλλο ανοιχτό rule στη 3240: {0} — έλεγξε αν πρέπει να είναι ανοιχτό για όλους.", a);
                    default: return m.Value;
                }
            });
        }

        // ---- JSON helpers
        static object[] Arr(object o)
        {
            if (o == null) return new object[0];
            var a = o as object[]; if (a != null) return a;
            var al = o as System.Collections.ArrayList; if (al != null) return al.ToArray();
            return new[] { o };
        }
        static Dictionary<string, object> D(object o) { return o as Dictionary<string, object> ?? new Dictionary<string, object>(); }
        static string S(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;
        }
        static bool B(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is bool && (bool)v; }
        static long L(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : 0;
        }

        // ---- Hyper-V snapshot (VMs + USB δίσκοι + tasks σε μία κλήση)
        public static Snapshot GetSnapshot()
        {
            var snap = new Snapshot();
            if (Demo)
            {
                snap.VMs = new List<VmInfo> {
                    new VmInfo { Name = "HomeAssistant", State = "Running", IPs = { "10.0.1.8" } },
                    new VmInfo { Name = "Accounting-WS", State = "Running", IPs = { "10.0.1.31" } },
                    new VmInfo { Name = "NetXMS", State = "Running", IPs = { "10.0.1.40" } },
                    new VmInfo { Name = "Test-Ubuntu", State = "Off" } };
                snap.Disks = new List<DiskInfo> {
                    new DiskInfo { Number = 3, Name = "WD Elements 25A3 USB Device", Size = 2000398934016, Serial = "WX12A3456789", UniqueId = "USBSTOR\\WD1", VM = "Accounting-WS", Offline = true },
                    new DiskInfo { Number = 4, Name = "SanDisk Ultra USB 3.0", Size = 61530439680, Serial = "4C530001231", UniqueId = "USBSTOR\\SD1", Removable = true },
                    new DiskInfo { Number = 5, Name = "Kingston DataTraveler 3.0", Size = 31004295168, Serial = "E0D55EA5", UniqueId = "USBSTOR\\KG1", Offline = true } };
                snap.BootTask = true;
                return snap;
            }

            string js = PS(@"
$a=@{}
$vms=@(Get-VM | Sort-Object Name)
foreach($vm in $vms){ foreach($hd in @(Get-VMHardDiskDrive -VM $vm)){ if($null -ne $hd.DiskNumber){ $a[[int]$hd.DiskNumber]=$vm.Name } } }
$v = @(foreach($vm in $vms){ [pscustomobject]@{ Name=$vm.Name; State=[string]$vm.State;
       IPs=@($vm.NetworkAdapters.IPAddresses | Where-Object { $_ -match '^\d+\.\d+\.\d+\.\d+$' -and $_ -notlike '169.254.*' }) } })
$rm=@{}; try { Get-CimInstance Win32_DiskDrive | ForEach-Object { $rm[[int]$_.Index] = ([string]$_.MediaType -like 'Removable*') } } catch {}
$d = @(Get-Disk | Where-Object { [string]$_.BusType -eq 'USB' } | Sort-Object Number | ForEach-Object {
  [pscustomobject]@{ Number=[int]$_.Number; Name=[string]$_.FriendlyName; Size=[int64]$_.Size; Serial=[string]$_.SerialNumber;
    UniqueId=[string]$_.UniqueId; Offline=[bool]$_.IsOffline; System=[bool]($_.IsBoot -or $_.IsSystem); Removable=[bool]$rm[[int]$_.Number]; VM=$a[[int]$_.Number] } })
foreach($n in @(" + Q(LogonTaskName) + "," + Q(BootTaskName) + @")){
  $o = Get-ScheduledTask -TaskPath " + Q(OldTaskPath) + @" -TaskName $n -ErrorAction SilentlyContinue
  if($o){ try { $x = Export-ScheduledTask -TaskPath " + Q(OldTaskPath) + @" -TaskName $n
    Register-ScheduledTask -TaskPath " + Q(TaskPath) + @" -TaskName $n -Xml $x -Force | Out-Null
    Unregister-ScheduledTask -TaskPath " + Q(OldTaskPath) + @" -TaskName $n -Confirm:$false } catch {} } }
try { $ts = New-Object -ComObject Schedule.Service; $ts.Connect(); $f = $ts.GetFolder('\ipfix')
  if($f.GetTasks(1).Count -eq 0 -and $f.GetFolders(0).Count -eq 0){ $ts.GetFolder('\').DeleteFolder('ipfix',0) } } catch {}
$t1=[bool](Get-ScheduledTask -TaskPath " + Q(TaskPath) + @" -TaskName " + Q(LogonTaskName) + @" -ErrorAction SilentlyContinue)
$t2=[bool](Get-ScheduledTask -TaskPath " + Q(TaskPath) + @" -TaskName " + Q(BootTaskName) + @" -ErrorAction SilentlyContinue)
ConvertTo-Json -InputObject ([pscustomobject]@{ VMs=$v; Disks=$d; Logon=$t1; Boot=$t2 }) -Compress -Depth 5");

            var root = D(J.DeserializeObject(js.Trim()));
            object o;
            if (root.TryGetValue("VMs", out o))
                foreach (var x in Arr(o))
                {
                    var d = D(x);
                    var vm = new VmInfo { Name = S(d, "Name"), State = S(d, "State") };
                    object ips; if (d.TryGetValue("IPs", out ips)) foreach (var ip in Arr(ips)) vm.IPs.Add(Convert.ToString(ip));
                    snap.VMs.Add(vm);
                }
            if (root.TryGetValue("Disks", out o))
                foreach (var x in Arr(o))
                {
                    var d = D(x);
                    snap.Disks.Add(new DiskInfo
                    {
                        Number = (int)L(d, "Number"), Name = (S(d, "Name") ?? "").Trim(), Size = L(d, "Size"),
                        Serial = (S(d, "Serial") ?? "").Trim(), UniqueId = (S(d, "UniqueId") ?? "").Trim(),
                        Offline = B(d, "Offline"), IsSystem = B(d, "System"), Removable = B(d, "Removable"),
                        VM = string.IsNullOrEmpty(S(d, "VM")) ? null : S(d, "VM")
                    });
                }
            snap.LogonTask = B(root, "Logon");
            snap.BootTask = B(root, "Boot");
            return snap;
        }

        public static void AttachDisk(int n, string vm)
        {
            if (Demo) { Thread.Sleep(600); return; }
            PS(@"
$n=" + n + @"; $vm=Get-VM -Name " + Q(vm) + @"
$d=Get-Disk -Number $n
if($d.IsBoot -or $d.IsSystem){ throw 'M:SYSDISK' }
$dd = Get-CimInstance Win32_DiskDrive -Filter ('Index=' + $n) -ErrorAction SilentlyContinue
if($dd -and ([string]$dd.MediaType -like 'Removable*')){ throw 'M:REMOVABLE' }
if(-not (Get-VMScsiController -VM $vm)){
  if($vm.State -ne 'Off'){ throw 'M:NOSCSI' }
  Add-VMScsiController -VM $vm }
if(-not $d.IsOffline){ Set-Disk -Number $n -IsOffline $true }
Add-VMHardDiskDrive -VM $vm -ControllerType SCSI -DiskNumber $n");
        }

        public static void DetachDisk(int n)
        {
            if (Demo) { Thread.Sleep(600); return; }
            PS(@"
$n=" + n + @"
foreach($vm in Get-VM){ Get-VMHardDiskDrive -VM $vm | Where-Object { $_.DiskNumber -eq $n } | Remove-VMHardDiskDrive }
Set-Disk -Number $n -IsOffline $false");
        }

        // ---- Επαναφορά αναθέσεων
        public static List<RestoreItem> RestoreRaw(List<Assignment> list, ICollection<string> force)
        {
            var res = new List<RestoreItem>();
            if (list.Count == 0) return res;
            if (Demo)
            {
                Thread.Sleep(700);
                foreach (var a in list) res.Add(new RestoreItem { Key = a.Key, Result = "ok", Number = a.LastNumber, Msg = T("Ήδη συνδεδεμένος") });
                return res;
            }
            var input = list.Select(a => new Dictionary<string, object> {
                { "Key", a.Key }, { "UniqueId", a.UniqueId ?? "" }, { "Serial", a.Serial ?? "" }, { "Size", a.Size },
                { "VM", a.VM }, { "LastNumber", a.LastNumber }, { "Force", force != null && force.Contains(a.Key) } }).ToList();
            string json = J.Serialize(input);

            string js = PS(@"
$list = ConvertFrom-Json -InputObject " + Q(json) + @"
$res = New-Object System.Collections.ArrayList
function R($k,$r,$n,$m){ [void]$res.Add([pscustomobject]@{Key=$k;Result=$r;Number=$n;Msg=[string]$m}) }

$svc = Get-Service usbipd -ErrorAction SilentlyContinue
if($svc -and $svc.Status -ne 'Running'){ try { Start-Service usbipd; R '' 'info' $null 'M:USBIPD_STARTED' } catch { R '' 'error' $null ('usbipd service: ' + $_.Exception.Message) } }

$usb = @(Get-Disk | Where-Object { [string]$_.BusType -eq 'USB' })
$allVm = @(Get-VM)
$plan = @()
foreach($a in $list){
  $d = $usb | Where-Object { ($a.UniqueId -and ([string]$_.UniqueId).Trim() -eq $a.UniqueId) -or
                             ($a.Serial -and ([string]$_.SerialNumber).Trim() -eq $a.Serial -and [int64]$_.Size -eq [int64]$a.Size) } | Select-Object -First 1
  $vm = $allVm | Where-Object { $_.Name -eq $a.VM } | Select-Object -First 1
  if(-not $d){ R $a.Key 'missing' $null 'M:MISSING'; continue }
  if(-not $vm){ R $a.Key 'novm' ([int]$d.Number) ('M:NOVM|' + $a.VM); continue }
  if($d.IsBoot -or $d.IsSystem){ R $a.Key 'error' ([int]$d.Number) 'M:SYSDISK'; continue }
  $plan += [pscustomobject]@{ A=$a; D=$d; VM=$vm; N=[int]$d.Number }
}

# cleanup: disk on wrong VM or stale disk number (numbering changed after reboot)
foreach($p in $plan){
  try {
    foreach($o in $allVm){
      if($o.Id -eq $p.VM.Id){ continue }
      Get-VMHardDiskDrive -VM $o | Where-Object { $_.DiskNumber -eq $p.N } | Remove-VMHardDiskDrive
    }
    if($null -ne $p.A.LastNumber -and [int]$p.A.LastNumber -ne $p.N){
      $old = [int]$p.A.LastNumber
      $wanted = @($plan | Where-Object { $_.VM.Id -eq $p.VM.Id } | ForEach-Object { $_.N })
      if($wanted -notcontains $old){ Get-VMHardDiskDrive -VM $p.VM | Where-Object { $_.DiskNumber -eq $old } | Remove-VMHardDiskDrive }
    }
  } catch { R $p.A.Key 'error' $p.N ('M:CLEANUP|' + $_.Exception.Message) }
}

foreach($p in $plan){
  try {
    $cur = @(Get-VMHardDiskDrive -VM $p.VM | Where-Object { $_.DiskNumber -eq $p.N })
    if($cur.Count -gt 0 -and $p.A.Force){ $cur | Remove-VMHardDiskDrive; $cur = @() }
    if($cur.Count -gt 0){ R $p.A.Key 'ok' $p.N ('M:ALREADY|' + $p.VM.Name); continue }
    if(-not (Get-VMScsiController -VM $p.VM)){
      if($p.VM.State -ne 'Off'){ throw 'M:NOSCSI' }
      Add-VMScsiController -VM $p.VM }
    if(-not $p.D.IsOffline){ Set-Disk -Number $p.N -IsOffline $true }
    Add-VMHardDiskDrive -VM $p.VM -ControllerType SCSI -DiskNumber $p.N
    R $p.A.Key 'attached' $p.N ('M:ATTACHED|' + $p.VM.Name)
  } catch { R $p.A.Key 'error' $p.N $_.Exception.Message }
}
ConvertTo-Json -InputObject @($res) -Compress");

            foreach (var x in Arr(J.DeserializeObject(js.Trim())))
            {
                var d = D(x);
                object n; d.TryGetValue("Number", out n);
                res.Add(new RestoreItem
                {
                    Key = S(d, "Key"), Result = S(d, "Result"), Msg = MapCodes(S(d, "Msg")),
                    Number = n == null ? (int?)null : Convert.ToInt32(n, CultureInfo.InvariantCulture)
                });
            }
            return res;
        }

        public static List<string> StartStoppedVms(IEnumerable<string> names)
        {
            var list = names.Distinct().ToList();
            if (Demo || list.Count == 0) return new List<string>();
            string js = J.Serialize(list);
            var o = PS(@"
$names = ConvertFrom-Json -InputObject " + Q(js) + @"
foreach($n in $names){
  $v = Get-VM -Name $n -ErrorAction SilentlyContinue
  if($v -and [string]$v.State -eq 'Off' -and [string]$v.AutomaticStartAction -ne 'Nothing'){
    try { Start-VM -VM $v; 'M:VMSTARTED|' + $n } catch { 'Start-VM ' + $n + ': ' + $_.Exception.Message } } }");
            return o.Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).Select(MapCodes).ToList();
        }

        // ---- Scheduled tasks
        public static void SetLogonTask(bool on, string exe)
        {
            if (Demo) { Thread.Sleep(500); return; }
            if (!on) { PS("Unregister-ScheduledTask -TaskPath " + Q(TaskPath) + " -TaskName " + Q(LogonTaskName) + " -Confirm:$false -ErrorAction SilentlyContinue"); return; }
            string user = WindowsIdentity.GetCurrent().Name;
            PS(@"
$a = New-ScheduledTaskAction -Execute " + Q(exe) + @" -Argument '--tray'
$t = New-ScheduledTaskTrigger -AtLogOn -User " + Q(user) + @"
$p = New-ScheduledTaskPrincipal -UserId " + Q(user) + @" -LogonType Interactive -RunLevel Highest
$s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 0) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskPath " + Q(TaskPath) + " -TaskName " + Q(LogonTaskName) + @" -Action $a -Trigger $t -Principal $p -Settings $s -Description 'HV USB Manager (tray)' -Force | Out-Null");
        }

        public static void SetBootTask(bool on, string exe)
        {
            if (Demo) { Thread.Sleep(500); return; }
            if (!on) { PS("Unregister-ScheduledTask -TaskPath " + Q(TaskPath) + " -TaskName " + Q(BootTaskName) + " -Confirm:$false -ErrorAction SilentlyContinue"); return; }
            PS(@"
$a = New-ScheduledTaskAction -Execute " + Q(exe) + @" -Argument '--restore'
$t = New-ScheduledTaskTrigger -AtStartup
$t.Delay = 'PT1M'
$p = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
$s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Minutes 15) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskPath " + Q(TaskPath) + " -TaskName " + Q(BootTaskName) + @" -Action $a -Trigger $t -Principal $p -Settings $s -Description 'HV USB Manager: restore USB disk passthrough to VMs at startup' -Force | Out-Null");
        }

        // ---- usbipd-win
        public static string UsbipdPath()
        {
            if (Demo) return "usbipd.exe";
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try { var p = Path.Combine(dir.Trim(), "usbipd.exe"); if (File.Exists(p)) return p; } catch { }
            }
            var pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "usbipd-win", "usbipd.exe");
            return File.Exists(pf) ? pf : null;
        }

        static string Usbipd(string args)
        {
            var p = UsbipdPath();
            if (p == null) throw new Exception(T("Το usbipd-win δεν είναι εγκατεστημένο."));
            return Exec(p, args);
        }

        public static string UsbipdVersion()
        {
            if (Demo) return "5.0.0";
            var v = Usbipd("--version").Trim();
            int plus = v.IndexOf('+'); return plus > 0 ? v.Substring(0, plus) : v;
        }

        public static string UsbipdService()
        {
            if (Demo) return "Running";
            try
            {
                var s = ServiceController.GetServices().FirstOrDefault(x => x.ServiceName.Equals("usbipd", StringComparison.OrdinalIgnoreCase));
                return s == null ? T("δεν βρέθηκε") : s.Status.ToString();
            }
            catch { return T("άγνωστο"); }
        }

        public static List<UsbDev> GetUsbDevices()
        {
            if (Demo) return new List<UsbDev> {
                new UsbDev { BusId = "1-3", VidPid = "10c4:ea60", Desc = "Silicon Labs CP210x USB to UART Bridge (Zigbee)", Shared = true, Client = "10.0.1.8", Guid = "a" },
                new UsbDev { BusId = "1-5", VidPid = "0529:0001", Desc = "SafeNet HASP HL (License dongle)", Shared = true, Guid = "b" },
                new UsbDev { BusId = "2-1", VidPid = "0781:5581", Desc = "USB Mass Storage Device", Storage = true },
                new UsbDev { BusId = "2-4", VidPid = "046d:c52b", Desc = "Logitech USB Input Device" },
                new UsbDev { BusId = null, VidPid = "1a86:7523", Desc = "USB-SERIAL CH340", Shared = true, Guid = "c" } };

            var root = D(J.DeserializeObject(Usbipd("state").Trim()));
            object devsObj; root.TryGetValue("Devices", out devsObj);
            var list = new List<UsbDev>();
            foreach (var o in Arr(devsObj))
            {
                var d = D(o);
                string inst = S(d, "InstanceId") ?? "";
                var m = Regex.Match(inst, "VID_([0-9A-Fa-f]{4})&PID_([0-9A-Fa-f]{4})");
                string desc = S(d, "Description") ?? T("(άγνωστη συσκευή)");
                list.Add(new UsbDev
                {
                    BusId = S(d, "BusId"),
                    VidPid = m.Success ? (m.Groups[1].Value + ":" + m.Groups[2].Value).ToLowerInvariant() : "",
                    Desc = desc,
                    Client = string.IsNullOrEmpty(S(d, "ClientIPAddress")) ? null : S(d, "ClientIPAddress"),
                    Guid = S(d, "PersistedGuid"),
                    Shared = !string.IsNullOrEmpty(S(d, "PersistedGuid")),
                    Storage = Regex.IsMatch(desc, "Mass Storage|Storage|Αποθήκευσης", RegexOptions.IgnoreCase)
                });
            }
            return list;
        }

        static string SafeBus(string b)
        {
            if (b == null || !Regex.IsMatch(b, @"^\d+-[\d.]+$")) throw new Exception(T("Μη έγκυρο BusId."));
            return b;
        }

        public static void Bind(string busid, bool force)
        {
            if (Demo) { Thread.Sleep(500); return; }
            Usbipd("bind --busid " + SafeBus(busid) + (force ? " --force" : ""));
        }

        public static void Unbind(UsbDev d)
        {
            if (Demo) { Thread.Sleep(500); return; }
            if (d.Connected) Usbipd("unbind --busid " + SafeBus(d.BusId));
            else
            {
                if (d.Guid == null || !Regex.IsMatch(d.Guid, "^[0-9a-fA-F-]{36}$")) throw new Exception(T("Μη έγκυρο GUID."));
                Usbipd("unbind --guid " + d.Guid);
            }
        }

        public static void Detach(string busid)
        {
            if (Demo) { Thread.Sleep(500); return; }
            Usbipd("detach --busid " + SafeBus(busid));
        }

        public static bool InstallUsbipd(out string output)
        {
            output = "";
            if (Demo) { Thread.Sleep(800); return true; }
            try
            {
                output = Exec("winget.exe", "install --exact --id dorssel.usbipd-win --silent --accept-package-agreements --accept-source-agreements");
                return true;
            }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }

        public static string Firewall(string vmName, string ip)
        {
            if (Demo) return T("Δημιουργήθηκε rule: USBIP 3240 from ") + vmName + " (" + ip + ")";
            return PS(@"
$n=" + Q("USBIP 3240 from " + vmName + " (" + ip + ")") + @"; $ip=" + Q(ip) + @"
if (Get-NetFirewallRule -DisplayName $n -ErrorAction SilentlyContinue) { 'M:FW_EXISTS|' + $n }
else { New-NetFirewallRule -DisplayName $n -Direction Inbound -Protocol TCP -LocalPort 3240 -RemoteAddress $ip -Action Allow -Profile Any | Out-Null; 'M:FW_CREATED|' + $n }
$o = Get-NetFirewallPortFilter -Protocol TCP | Where-Object { $_.LocalPort -contains '3240' } | Get-NetFirewallRule |
     Where-Object { $_.DisplayName -ne $n -and [string]$_.Enabled -eq 'True' -and [string]$_.Direction -eq 'Inbound' }
foreach($x in $o){ 'M:FW_OTHER|' + $x.DisplayName }").Trim().Replace("\r", "").Split('\n').Select(MapCodes).Aggregate((x, y) => x + "\n" + y);
        }

        // ---- Network
        public static List<string> HostIPs()
        {
            if (Demo) return new List<string> { "10.0.1.254", "172.20.10.1" };
            var l = new List<string>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var a in ni.GetIPProperties().UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var s = a.Address.ToString();
                    if (s.StartsWith("169.254.") || s.StartsWith("127.")) continue;
                    if (!l.Contains(s)) l.Add(s);
                }
            }
            l.Sort(); return l;
        }

        public static string BestHost(string vmIp, List<string> hosts)
        {
            IPAddress a;
            if (!string.IsNullOrEmpty(vmIp) && IPAddress.TryParse(vmIp, out a))
            {
                var pre = string.Join(".", vmIp.Split('.').Take(3)) + ".";
                var m = hosts.FirstOrDefault(h => h.StartsWith(pre));
                if (m != null) return m;
            }
            return hosts.FirstOrDefault() ?? "";
        }

        // ---- Αυτόματη σύνδεση σε Windows guest μέσω PowerShell Direct (εγκαθιστά το usbip-win2 αν λείπει)
        public static string AutoConnectWindows(string vm, string user, string pass, string host, string busId)
        {
            if (Demo) { Thread.Sleep(1500); return "M:GUEST_INSTALLING|USBip-x64.exe\nM:GUEST_INSTALLED\nM:GUEST_ATTACHED"; }
            var env = new Dictionary<string, string> { { "HVUSB_U", user }, { "HVUSB_P", pass } };
            string o = PS(@"
$vmName=" + Q(vm) + @"; $h=" + Q(host) + @"; $b=" + Q(busId) + @"
$sec=ConvertTo-SecureString $env:HVUSB_P -AsPlainText -Force
$cred=New-Object System.Management.Automation.PSCredential($env:HVUSB_U,$sec)
$s=New-PSSession -VMName $vmName -Credential $cred
try {
  $exe='C:\Program Files\USBip\usbip.exe'
  $has=Invoke-Command -Session $s -ArgumentList $exe { param($e) Test-Path $e }
  if(-not $has){
    $cache=Join-Path $env:ProgramData 'HVUsbManager\cache'
    New-Item -ItemType Directory -Force $cache | Out-Null
    [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
    $rel=Invoke-RestMethod -UseBasicParsing -Headers @{ 'User-Agent'='HVUsbManager' } 'https://api.github.com/repos/vadimgrn/usbip-win2/releases/latest'
    $as=@($rel.assets | Where-Object { $_.name -match '\.exe$' -and $_.name -notmatch 'arm' })
    $a=@($as | Where-Object { $_.name -match 'x64' }) + $as | Select-Object -First 1
    if(-not $a){ throw 'M:NOINSTALLER' }
    $f=Join-Path $cache $a.name
    if(-not (Test-Path $f)){ Invoke-WebRequest -UseBasicParsing -Uri $a.browser_download_url -OutFile $f }
    'M:GUEST_INSTALLING|' + $a.name
    $dst='C:\Windows\Temp\' + $a.name
    Copy-Item -Path $f -Destination $dst -ToSession $s -Force
    $rc=Invoke-Command -Session $s -ArgumentList $dst { param($p) (Start-Process -FilePath $p -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -Wait -PassThru).ExitCode }
    $has=Invoke-Command -Session $s -ArgumentList $exe { param($e) Test-Path $e }
    if(-not $has){ throw ('M:GUEST_INSTALL_FAIL|' + $rc) }
    'M:GUEST_INSTALLED'
  }
  $r=Invoke-Command -Session $s -ArgumentList $exe,$h,$b {
    param($e,$h,$b)
    $o=(& $e attach -r $h -b $b 2>&1 | Out-String).Trim()
    $code=$LASTEXITCODE
    $act=New-ScheduledTaskAction -Execute $e -Argument ('attach -r ' + $h + ' -b ' + $b)
    $trg=New-ScheduledTaskTrigger -AtStartup; $trg.Delay='PT30S'
    $pr=New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
    Register-ScheduledTask -TaskName ('USBIP ' + $b) -Action $act -Trigger $trg -Principal $pr -Force | Out-Null
    [pscustomobject]@{ Code=$code; Out=$o } }
  if($r.Code -ne 0 -and $r.Out -notmatch 'already'){ throw ('M:GUEST_ATTACH_FAIL|' + ($r.Out -replace '[\r\n]+',' ')) }
  'M:GUEST_ATTACHED'
} finally { Remove-PSSession $s -ErrorAction SilentlyContinue }", env);
            return o;
        }

        // ---- Linux guest: σενάριο που τρέχει μέσα στο VM μέσω SSH (εγκαθιστά το usbip αν λείπει)
        public static string LinuxScript(string host, string busId)
        {
            string unit = "usbip-" + busId;
            string sh =
"set -e\n" +
"if ! command -v usbip >/dev/null 2>&1; then\n" +
"  echo '>> Installing usbip...'\n" +
"  if command -v apt-get >/dev/null 2>&1; then\n" +
"    apt-get update -qq\n" +
"    if apt-cache show usbip >/dev/null 2>&1; then apt-get install -y usbip hwdata\n" +
"    else apt-get install -y linux-tools-generic \"linux-tools-$(uname -r)\" hwdata || apt-get install -y linux-tools-generic hwdata; fi\n" +
"  elif command -v dnf >/dev/null 2>&1; then dnf install -y usbip\n" +
"  elif command -v zypper >/dev/null 2>&1; then zypper -n install usbip\n" +
"  elif command -v pacman >/dev/null 2>&1; then pacman -S --noconfirm usbip\n" +
"  else echo 'Unsupported distribution - install usbip manually.'; exit 1; fi\n" +
"fi\n" +
"U=$(command -v usbip || ls /usr/lib/linux-tools/*/usbip 2>/dev/null | tail -1)\n" +
"modprobe vhci-hcd || true\n" +
"$U attach -r " + host + " -b " + busId + " || echo '(attach: already attached or failed - see above)'\n" +
"cat > /etc/systemd/system/" + unit + ".service <<EOF\n" +
"[Unit]\nDescription=USB/IP attach " + busId + " from " + host + "\nAfter=network-online.target\nWants=network-online.target\n\n" +
"[Service]\nType=oneshot\nRemainAfterExit=yes\nExecStartPre=-/bin/sh -c 'modprobe vhci-hcd'\nExecStart=$U attach -r " + host + " -b " + busId + "\n\n" +
"[Install]\nWantedBy=multi-user.target\nEOF\n" +
"systemctl daemon-reload && systemctl enable " + unit + ".service\n" +
"echo; echo '>> Done. The device is attached and will reattach at every boot.'\n";
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(sh));
        }

        public static string GuestCommands(bool windows, UsbDev d, string host)
        {
            string warn = d.Shared ? "" : T("ΠΡΟΣΟΧΗ: η συσκευή δεν είναι shared ακόμα — πάτα πρώτα «Share».");
            string b = d.BusId;
            string t;
            if (windows)
            {
                t =
"REM " + d.Desc + "  [" + b + "]  —  Windows guest\n" +
(warn != "" ? "REM " + warn + "\n" : "") +
T("REM 1) Εγκατάσταση usbip-win2 στο VM:\n") +
"REM    https://github.com/vadimgrn/usbip-win2/releases\n" +
T("REM 2) Έλεγχος ότι φαίνεται η συσκευή:\n") +
"usbip list -r " + host + "\n" +
T("REM 3) Σύνδεση:\n") +
"usbip attach -r " + host + " -b " + b + "\n" +
T("REM 4) Αυτόματη σύνδεση σε κάθε εκκίνηση (cmd ως Administrator,\n") +
T("REM    έλεγξε το path του usbip.exe):\n") +
"schtasks /Create /F /RU SYSTEM /SC ONSTART /DELAY 0000:30 /TN \"USBIP " + b + "\" /TR \"\\\"C:\\Program Files\\USBip\\usbip.exe\\\" attach -r " + host + " -b " + b + "\"\n";
            }
            else
            {
                t =
"# " + d.Desc + "  [" + b + "]  —  Linux guest\n" +
(warn != "" ? "# " + warn + "\n" : "") +
"# Debian: sudo apt install usbip  |  Ubuntu: sudo apt install linux-tools-generic hwdata\n" +
"sudo modprobe vhci-hcd\n" +
"usbip list -r " + host + "\n" +
"sudo usbip attach -r " + host + " -b " + b + "\n" +
"\n" +
T("# Αυτόματη σύνδεση σε κάθε εκκίνηση (systemd):\n") +
"sudo tee /etc/systemd/system/usbip-" + b + ".service >/dev/null <<'EOF'\n" +
"[Unit]\n" +
"Description=USB/IP attach " + b + " from " + host + "\n" +
"After=network-online.target\n" +
"Wants=network-online.target\n" +
"\n" +
"[Service]\n" +
"Type=oneshot\n" +
"RemainAfterExit=yes\n" +
"ExecStartPre=/bin/sh -c 'modprobe vhci-hcd'\n" +
"ExecStart=/bin/sh -c 'usbip attach -r " + host + " -b " + b + "'\n" +
"\n" +
"[Install]\n" +
"WantedBy=multi-user.target\n" +
"EOF\n" +
"sudo systemctl daemon-reload && sudo systemctl enable --now usbip-" + b + ".service\n" +
"\n" +
T("# HAOS: δεν έχει usbip client — θέλει community add-on (USB/IP client) με Protection mode OFF.\n");
            }
            return t.Replace("\n", "\r\n");
        }

        public static string SizeText(long bytes)
        {
            double gb = bytes / 1073741824.0;
            if (gb >= 1000) return (gb / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " TB";
            return gb.ToString(gb >= 100 ? "0" : "0.0", CultureInfo.InvariantCulture) + " GB";
        }
    }

    // ============================================================ Restore logic (κοινή για UI και boot task)
    static class Restorer
    {
        // boot = true: τρέχει από το scheduled task (ξαναδοκιμάζει για δίσκους που αργούν, ξεκινά VMs)
        public static string Run(bool boot, ICollection<string> force, out List<RestoreItem> items)
        {
            var cfg = Store.Load();
            items = new List<RestoreItem>();
            string mode = boot ? T("εκκίνηση") : T("χειροκίνητα/αυτόματα");
            if (cfg.Disks.Count == 0)
            {
                string none = DateTime.Now.ToString("dd/MM HH:mm") + T(" — καμία αποθηκευμένη ανάθεση");
                if (boot) { Store.FileLog(T("Επαναφορά (") + mode + T("): καμία αποθηκευμένη ανάθεση")); Store.Update(c => { c.LastRestore = none; return true; }); }
                return none;
            }
            if (boot) Store.FileLog(T("Επαναφορά (") + mode + "): " + cfg.Disks.Count + T(" αναθέσεις"));

            int attempts = boot ? 6 : 1;
            for (int i = 0; i < attempts; i++)
            {
                items = Backend.RestoreRaw(cfg.Disks, force);
                if (!items.Any(x => x.Result == "missing") || i == attempts - 1) break;
                if (boot) Store.FileLog(T("Κάποιοι δίσκοι δεν φάνηκαν ακόμα — νέα προσπάθεια σε 20″"));
                Thread.Sleep(20000);
            }

            if (boot && cfg.StartVms)
            {
                var vmNames = items.Where(x => x.Result == "ok" || x.Result == "attached")
                                   .Select(x => cfg.Disks.FirstOrDefault(a => a.Key == x.Key))
                                   .Where(a => a != null).Select(a => a.VM);
                try
                {
                    foreach (var l in Backend.StartStoppedVms(vmNames))
                        items.Add(new RestoreItem { Key = "", Result = "info", Msg = l });
                }
                catch (Exception ex) { items.Add(new RestoreItem { Key = "", Result = "error", Msg = "Start-VM: " + ex.Message }); }
            }

            int ok = items.Count(x => x.Result == "ok"), att = items.Count(x => x.Result == "attached");
            int miss = items.Count(x => x.Result == "missing"), err = items.Count(x => x.Result == "error" || x.Result == "novm");
            string summary = DateTime.Now.ToString("dd/MM HH:mm") + " — " +
                             T("εντάξει: ") + ok + T(" · συνδέθηκαν: ") + att + T(" · λείπουν: ") + miss + T(" · σφάλματα: ") + err;

            var itemsCopy = items;
            Store.Update(c =>
            {
                foreach (var it in itemsCopy.Where(x => (x.Result == "ok" || x.Result == "attached") && x.Number.HasValue))
                {
                    var a = c.Disks.FirstOrDefault(z => z.Key == it.Key);
                    if (a != null) a.LastNumber = it.Number;
                }
                c.LastRestore = summary;
                return true;
            });

            foreach (var it in items)
            {
                var a = cfg.Disks.FirstOrDefault(z => z.Key == it.Key);
                string who = a != null ? a.Name + " → " + a.VM : "";
                if (boot || it.Result != "ok") Store.FileLog("  [" + it.Result + "] " + who + (who != "" ? ": " : "") + it.Msg);
            }
            if (boot) Store.FileLog(T("Τέλος: ") + summary);
            return summary;
        }
    }

    // ============================================================ Theme & controls
    static class Theme
    {
        public static readonly Color Sidebar = Color.FromArgb(17, 24, 39);
        public static readonly Color SidebarHover = Color.FromArgb(31, 41, 55);
        public static readonly Color SidebarText = Color.FromArgb(156, 163, 175);
        public static readonly Color Bg = Color.FromArgb(243, 244, 246);
        public static readonly Color Text = Color.FromArgb(17, 24, 39);
        public static readonly Color Muted = Color.FromArgb(107, 114, 128);
        public static readonly Color Border = Color.FromArgb(229, 231, 235);
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentHover = Color.FromArgb(29, 78, 216);
        public static readonly Color AccentSoft = Color.FromArgb(219, 234, 254);
        public static readonly Color Danger = Color.FromArgb(220, 38, 38);
        public static readonly Color DangerHover = Color.FromArgb(185, 28, 28);
        public static readonly Color Warn = Color.FromArgb(180, 83, 9);
        public static readonly Color Ok = Color.FromArgb(22, 163, 74);
        public static readonly Color Hover = Color.FromArgb(249, 250, 251);

        public const string FontName = "Segoe UI";
        public static readonly Font Body = new Font(FontName, 9.75f);
        public static readonly Font BodyBold = new Font(FontName, 9.75f, FontStyle.Bold);
        public static readonly Font Small = new Font(FontName, 8.75f);
        public static readonly Font Caption = new Font(FontName, 8f, FontStyle.Bold);
        public static readonly Font BadgeFont = new Font(FontName, 8.5f, FontStyle.Bold);
        public static readonly Font Title = new Font(FontName, 19f, FontStyle.Bold);
        public static readonly Font CardTitle = new Font(FontName, 13f, FontStyle.Bold);
        public static readonly Font Logo = new Font(FontName, 13.5f, FontStyle.Bold);
        public static readonly Font Nav = new Font(FontName, 10.25f);
        public static readonly Font NavBold = new Font(FontName, 10.25f, FontStyle.Bold);
        public static readonly Font Mono = new Font("Consolas", 9.25f);

        public static void BadgeColors(string kind, out Color bg, out Color fg)
        {
            switch (kind)
            {
                case "ok": bg = Color.FromArgb(220, 252, 231); fg = Color.FromArgb(22, 101, 52); break;
                case "info": bg = Color.FromArgb(219, 234, 254); fg = Color.FromArgb(30, 64, 175); break;
                case "warn": bg = Color.FromArgb(254, 243, 199); fg = Color.FromArgb(146, 64, 14); break;
                case "danger": bg = Color.FromArgb(254, 226, 226); fg = Color.FromArgb(153, 27, 27); break;
                default: bg = Color.FromArgb(243, 244, 246); fg = Color.FromArgb(55, 65, 81); break;
            }
        }

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            int d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void DrawPill(Graphics g, Rectangle r, string text, string kind)
        {
            Color bg, fg; BadgeColors(kind, out bg, out fg);
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Round(r, r.Height / 2)) using (var b = new SolidBrush(bg)) g.FillPath(b, p);
            g.SmoothingMode = old;
            TextRenderer.DrawText(g, text, BadgeFont, r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        public static string Up(string t)
        {
            if (Lang.Code != "el") return t.ToUpper(Lang.Culture);
            var n = t.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var ch in n) if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            return sb.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant().Replace('ς', 'Σ');
        }
    }

    class Card : Panel
    {
        public Card() { BackColor = Color.White; ResizeRedraw = true; DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var p = new Pen(Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    class Badge : Control
    {
        string kind = "muted";
        public Badge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Color.White; Height = 26;
        }
        public void Set(string text, string k)
        {
            kind = k; Text = text;
            var sz = TextRenderer.MeasureText(text ?? "", Theme.BadgeFont);
            Size = new Size(sz.Width + 22, 26);
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            Theme.DrawPill(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), Text, kind);
        }
    }

    class Toggle : Control
    {
        bool on;
        public event EventHandler Toggled;
        public Toggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Size = new Size(46, 26); Cursor = Cursors.Hand; BackColor = Color.White;
        }
        public bool Checked { get { return on; } set { on = value; Invalidate(); } }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!Enabled) return;
            on = !on; Invalidate();
            if (Toggled != null) Toggled(this, EventArgs.Empty);
        }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            var track = new Rectangle(0, 2, Width - 1, Height - 5);
            Color c = on ? Theme.Accent : Color.FromArgb(209, 213, 219);
            if (!Enabled) c = Color.FromArgb(c.A / 2 + 60, c);
            using (var p = Theme.Round(track, track.Height / 2)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
            int k = track.Height - 6;
            int x = on ? track.Right - k - 3 : track.X + 3;
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x, track.Y + 3, k, k);
        }
    }

    // ============================================================ Main form
    class MainForm : Form
    {
        readonly List<Panel> pages = new List<Panel>();
        readonly List<Button> navs = new List<Button>();
        readonly List<Label> wrapLabels = new List<Label>();
        readonly List<Control> busyLock = new List<Control>();

        Label status, sideHost, sideUsbipd;
        TextBox logBox;
        bool busy, suppress, allowShow, exiting, firstRefresh = true, trayHintShown;
        NotifyIcon tray;

        Config cfg = new Config();
        List<VmInfo> vms = new List<VmInfo>();
        List<DiskInfo> disks = new List<DiskInfo>();
        List<UsbDev> devs = new List<UsbDev>();
        List<string> hostIps = new List<string>();
        HashSet<string> lastPresent = new HashSet<string>();
        List<string> newlyPresent = new List<string>();
        bool usbipdOk, logonTask, bootTask; string usbipdVer, usbipdSvc, usbipdErr;

        // disks page
        DataGridView dGrid; Label dCount, dName, dInfo, dPersist; Badge dBadge; ComboBox dVm;
        Button dAttach, dDetach, dOnline, dReattach, dForget;
        // usb page
        DataGridView uGrid; Label uCount, uName, uInfo, uHint, uMissing; Badge uBadge;
        Button uShare, uUnshare, uKick, uInstall, uCopy, uFw, uAuto, dGoUsb; CheckBox uForce; Label dRemovable;
        ComboBox uVm, uHost; TextBox uVmIp, uCmd; RadioButton uWin, uLin;
        // settings page
        Toggle tLogon, tTray, tBoot, tReattach, tStartVms; Label sLastRestore, sExePath, sSaved;

        System.Windows.Forms.Timer devTimer;

        public bool Rebuild;
        ComboBox sLang;

        public MainForm(bool startHidden, int startPage = -1)
        {
            allowShow = !startHidden;
            Text = "HV USB Manager — " + Environment.MachineName;
            Size = new Size(1320, 860);
            MinimumSize = new Size(1080, 720);
            StartPosition = FormStartPosition.CenterScreen;
            Font = Theme.Body;
            BackColor = Theme.Bg;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            status = new Label
            {
                Dock = DockStyle.Bottom, Height = 32, BackColor = Color.White, ForeColor = Theme.Muted,
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(18, 0, 0, 0), Text = T("Έτοιμο"), Font = Theme.Small
            };
            status.Paint += (s, e) => { using (var p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 0, 0, status.Width, 0); };
            content.Controls.Add(status);

            var pDisks = BuildDiskPage();
            var pUsb = BuildUsbPage();
            var pSet = BuildSettingsPage();
            var pLog = BuildLogPage();
            foreach (var p in new[] { pDisks, pUsb, pSet, pLog }) { content.Controls.Add(p); p.BringToFront(); pages.Add(p); }

            var sidebar = BuildSidebar(new[] {
                Tuple.Create(T("USB δίσκοι"), pDisks),
                Tuple.Create(T("Συσκευές USB/IP"), pUsb),
                Tuple.Create(T("Ρυθμίσεις"), pSet),
                Tuple.Create(T("Καταγραφή"), pLog) });

            Controls.Add(content);
            Controls.Add(sidebar);
            content.BringToFront();

            int start = 0;
            foreach (var a in Environment.GetCommandLineArgs()) if (a.StartsWith("--page=")) int.TryParse(a.Substring(7), out start);
            if (startPage >= 0) start = startPage;
            start = Math.Max(0, Math.Min(pages.Count - 1, start));
            ShowPage(pages[start], navs[start]);

            BuildTray();

            devTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            devTimer.Tick += async (s, e) =>
            {
                devTimer.Stop();
                if (busy) { devTimer.Start(); return; }
                Log(T("Άλλαξαν οι USB συσκευές του host — ανανέωση"));
                await RefreshAll(null);
                await AutoReattach();
            };

            var startTimer = new System.Windows.Forms.Timer { Interval = 300 };
            startTimer.Tick += async (s, e) =>
            {
                startTimer.Stop(); startTimer.Dispose();
                Log(T("Εκκίνηση στον ") + Environment.MachineName + (allowShow ? "" : " (tray)"));
                await RefreshAll();
                await AutoReattach();
            };
            startTimer.Start();
        }

        // ------------------------------------------------ tray / visibility
        protected override void SetVisibleCore(bool value)
        {
            if (!allowShow) { value = false; if (!IsHandleCreated) CreateHandle(); }
            base.SetVisibleCore(value);
        }

        public void ShowFromTray()
        {
            allowShow = true;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate(); BringToFront();
        }

        void BuildTray()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add(T("Άνοιγμα"), null, (s, e) => ShowFromTray());
            menu.Items.Add(T("Επαναφορά αναθέσεων τώρα"), null, async (s, e) => await RestoreNow());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(T("Έξοδος"), null, (s, e) => { exiting = true; Close(); });
            tray = new NotifyIcon { Text = "HV USB Manager", Icon = Icon ?? SystemIcons.Application, ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += (s, e) => ShowFromTray();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing && cfg.CloseToTray)
            {
                e.Cancel = true;
                Hide();
                if (!trayHintShown)
                {
                    tray.ShowBalloonTip(3000, "HV USB Manager", T("Συνεχίζει να τρέχει στο tray και παρακολουθεί τα USB."), ToolTipIcon.Info);
                    trayHintShown = true;
                }
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            base.OnFormClosed(e);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0219 && devTimer != null) { devTimer.Stop(); devTimer.Start(); } // WM_DEVICECHANGE
        }

        // ------------------------------------------------ builders
        Panel BuildSidebar(Tuple<string, Panel>[] items)
        {
            var sb = new Panel { Dock = DockStyle.Left, Width = 236, BackColor = Theme.Sidebar };

            var logo = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = Theme.Sidebar };
            logo.Paint += (s, e) =>
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = new Rectangle(22, 26, 38, 38);
                using (var p = Theme.Round(r, 9)) using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, p);
                using (var pen = new Pen(Color.White, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, 41, 33, 41, 57);
                    g.DrawLine(pen, 41, 49, 33, 43); g.DrawLine(pen, 33, 43, 33, 39);
                    g.DrawLine(pen, 41, 46, 49, 40); g.DrawLine(pen, 49, 40, 49, 37);
                }
                using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, 37.5f, 55, 7, 7);
                TextRenderer.DrawText(g, "HV USB Manager", Theme.Logo, new Point(70, 27), Color.White);
                TextRenderer.DrawText(g, "Hyper-V · USB passthrough", Theme.Small, new Point(71, 50), Theme.SidebarText);
            };

            var navPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                Height = items.Length * 48 + 16, BackColor = Theme.Sidebar, Padding = new Padding(0, 8, 0, 8)
            };
            foreach (var it in items)
            {
                var page = it.Item2;
                var b = new Button
                {
                    Text = it.Item1, Width = 236, Height = 46, FlatStyle = FlatStyle.Flat, Font = Theme.Nav,
                    TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(26, 0, 0, 0), Margin = new Padding(0, 0, 0, 2),
                    ForeColor = Theme.SidebarText, BackColor = Theme.Sidebar, Cursor = Cursors.Hand, Tag = false, UseVisualStyleBackColor = false
                };
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = Theme.SidebarHover;
                b.FlatAppearance.MouseDownBackColor = Theme.SidebarHover;
                b.Paint += (s, e) =>
                {
                    if ((bool)b.Tag) using (var br = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(br, 0, 10, 4, b.Height - 20);
                };
                b.Click += (s, e) => ShowPage(page, b);
                navs.Add(b); navPanel.Controls.Add(b);
            }

            var info = new Panel { Dock = DockStyle.Bottom, Height = 96, BackColor = Theme.Sidebar, Padding = new Padding(24, 0, 12, 16) };
            info.Paint += (s, e) => { using (var p = new Pen(Theme.SidebarHover)) e.Graphics.DrawLine(p, 20, 0, info.Width - 20, 0); };
            sideHost = new Label { AutoSize = false, Dock = DockStyle.Top, Height = 34, ForeColor = Color.White, Font = Theme.BodyBold, TextAlign = ContentAlignment.BottomLeft, Text = Environment.MachineName };
            sideUsbipd = new Label { AutoSize = false, Dock = DockStyle.Top, Height = 24, ForeColor = Theme.SidebarText, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft, Text = "usbipd: …" };
            var brand = new Label { AutoSize = false, Dock = DockStyle.Bottom, Height = 20, ForeColor = Color.FromArgb(75, 85, 99), Font = Theme.Small, Text = "v1.0.1 · N. Makrygennis" };
            info.Controls.Add(brand); info.Controls.Add(sideUsbipd); info.Controls.Add(sideHost);

            sb.Controls.Add(info);
            sb.Controls.Add(navPanel);
            sb.Controls.Add(logo);
            return sb;
        }

        Panel MakePage(string title, string subtitle, out Panel body, out FlowLayoutPanel actions)
        {
            var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(32, 22, 32, 24), BackColor = Theme.Bg, Visible = false };
            var header = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = Theme.Bg };
            var t = new Label { Text = title, Font = Theme.Title, ForeColor = Theme.Text, AutoSize = true, Location = new Point(-2, 0) };
            var s = new Label { Text = subtitle, Font = Theme.Body, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(0, 42) };
            actions = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 360, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, 6, 0, 0) };
            header.Controls.Add(actions); header.Controls.Add(t); header.Controls.Add(s);
            body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            page.Controls.Add(body); page.Controls.Add(header); body.BringToFront();
            return page;
        }

        static Button MkBtn(string text, string kind, int width = 0)
        {
            var b = new Button
            {
                Text = text, FlatStyle = FlatStyle.Flat, Height = 40, Font = Theme.BodyBold, Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false, Margin = new Padding(0, 6, 0, 0)
            };
            if (width > 0) b.Width = width;
            b.FlatAppearance.BorderSize = 0;
            switch (kind)
            {
                case "primary":
                    b.BackColor = Theme.Accent; b.ForeColor = Color.White;
                    b.FlatAppearance.MouseOverBackColor = Theme.AccentHover; b.FlatAppearance.MouseDownBackColor = Theme.AccentHover; break;
                case "danger":
                    b.BackColor = Theme.Danger; b.ForeColor = Color.White;
                    b.FlatAppearance.MouseOverBackColor = Theme.DangerHover; b.FlatAppearance.MouseDownBackColor = Theme.DangerHover; break;
                default:
                    b.BackColor = Color.White; b.ForeColor = Theme.Text; b.FlatAppearance.BorderSize = 1;
                    b.FlatAppearance.BorderColor = Color.FromArgb(209, 213, 219);
                    b.FlatAppearance.MouseOverBackColor = Theme.Hover; b.FlatAppearance.MouseDownBackColor = Theme.Border; break;
            }
            b.EnabledChanged += (s, e) =>
            {
                if (kind == "secondary") return;
                b.BackColor = b.Enabled ? (kind == "danger" ? Theme.Danger : Theme.Accent) : Color.FromArgb(203, 213, 225);
            };
            return b;
        }

        DataGridView MakeGrid(string emptyText)
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, AllowUserToResizeColumns = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White, BorderStyle = BorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(240, 241, 243), EnableHeadersVisualStyles = false,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None, ColumnHeadersHeight = 42,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing, Tag = emptyText,
                StandardTab = true, ScrollBars = ScrollBars.Vertical
            };
            g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(249, 250, 251);
            g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
            g.ColumnHeadersDefaultCellStyle.Font = Theme.Caption;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(249, 250, 251);
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(10, 0, 0, 0);
            g.DefaultCellStyle.Font = Theme.Body;
            g.DefaultCellStyle.ForeColor = Theme.Text;
            g.DefaultCellStyle.SelectionBackColor = Theme.AccentSoft;
            g.DefaultCellStyle.SelectionForeColor = Theme.Text;
            g.DefaultCellStyle.Padding = new Padding(10, 0, 4, 0);
            g.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            g.RowTemplate.Height = 46;
            typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(g, true, null);

            g.CellPainting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || g.Columns[e.ColumnIndex].Name != "status") return;
                bool selRow = (e.State & DataGridViewElementStates.Selected) != 0;
                using (var bg = new SolidBrush(selRow ? Theme.AccentSoft : Color.White)) e.Graphics.FillRectangle(bg, e.CellBounds);
                using (var gp = new Pen(g.GridColor)) e.Graphics.DrawLine(gp, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
                string text = Convert.ToString(e.Value);
                string kind = g.Rows[e.RowIndex].Cells[e.ColumnIndex].Tag as string ?? "muted";
                var sz = TextRenderer.MeasureText(text, Theme.BadgeFont);
                var r = new Rectangle(e.CellBounds.X + 10, e.CellBounds.Y + (e.CellBounds.Height - 24) / 2, Math.Min(sz.Width + 20, e.CellBounds.Width - 14), 24);
                Theme.DrawPill(e.Graphics, r, text, kind);
                e.Handled = true;
            };
            g.Paint += (s, e) =>
            {
                if (g.Rows.Count > 0) return;
                var r = new Rectangle(20, g.ColumnHeadersHeight, g.Width - 40, g.Height - g.ColumnHeadersHeight);
                TextRenderer.DrawText(e.Graphics, (string)g.Tag, Theme.Body, r, Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            };
            return g;
        }

        static void AddCol(DataGridView g, string name, string header, int weight)
        {
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = Theme.Up(header), FillWeight = weight, SortMode = DataGridViewColumnSortMode.NotSortable });
        }

        Card ListCard(DataGridView g, string title, out Label count)
        {
            var c = new Card { Dock = DockStyle.Fill, Padding = new Padding(1), Margin = new Padding(0, 0, 12, 0) };
            var head = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = Color.White };
            count = new Label { Text = title, Font = Theme.CardTitle, ForeColor = Theme.Text, AutoSize = true, Location = new Point(18, 15) };
            head.Controls.Add(count);
            c.Controls.Add(g); c.Controls.Add(head); g.BringToFront();
            return c;
        }

        static bool IsInside(Control c, Control root)
        {
            for (var p = c.Parent; p != null; p = p.Parent) if (p == root) return true;
            return false;
        }

        void HookWrap(TableLayoutPanel t, int reserve)
        {
            t.SizeChanged += (s, e) =>
            {
                int w = Math.Max(120, t.ClientSize.Width - reserve);
                foreach (var l in wrapLabels) if (IsInside(l, t)) l.MaximumSize = new Size(w, 0);
            };
        }

        Card DetailCard(out TableLayoutPanel tl)
        {
            var c = new Card { Dock = DockStyle.Fill, Padding = new Padding(24, 20, 24, 20), Margin = new Padding(12, 0, 0, 0), AutoScroll = true };
            tl = NewColumn();
            tl.Dock = DockStyle.Top;
            HookWrap(tl, 4);
            c.Controls.Add(tl);
            busyLock.Add(tl);
            return c;
        }

        static TableLayoutPanel NewColumn()
        {
            var t = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, BackColor = Color.White };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return t;
        }

        static TableLayoutPanel Split(Control left, Control right)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.Bg };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.Controls.Add(left, 0, 0); t.Controls.Add(right, 1, 0);
            return t;
        }

        static void Row(TableLayoutPanel t, Control c, int top = 0, bool stretch = true)
        {
            c.Margin = new Padding(0, top, 0, 0);
            c.Anchor = stretch ? AnchorStyles.Left | AnchorStyles.Right : AnchorStyles.Left;
            t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(c, 0, t.RowCount - 1);
        }

        static Label Cap(string text)
        {
            return new Label { Text = Theme.Up(text), Font = Theme.Caption, ForeColor = Theme.Muted, AutoSize = true };
        }

        Label Wrap(string text, Font f, Color c)
        {
            var l = new Label { Text = text, Font = f, ForeColor = c, AutoSize = true, MaximumSize = new Size(380, 0) };
            wrapLabels.Add(l);
            return l;
        }

        static Panel Sep() { return new Panel { Height = 1, BackColor = Theme.Border }; }

        static ComboBox MkCombo(bool editable = false)
        {
            return new ComboBox
            {
                DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat, Font = Theme.Body, IntegralHeight = false, MaxDropDownItems = 14
            };
        }

        static TableLayoutPanel Two(Control a, Control b)
        {
            var t = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.White, Margin = Padding.Empty };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            a.Anchor = AnchorStyles.Left | AnchorStyles.Right; a.Margin = new Padding(0, a.Margin.Top, 6, 0);
            b.Anchor = AnchorStyles.Left | AnchorStyles.Right; b.Margin = new Padding(6, b.Margin.Top, 0, 0);
            t.Controls.Add(a, 0, 0); t.Controls.Add(b, 1, 0);
            return t;
        }

        static TableLayoutPanel Stack(params Control[] cs)
        {
            var t = NewColumn();
            int top = 0;
            foreach (var c in cs) { Row(t, c, top, !(c is Label)); top = 6; }
            return t;
        }

        // ------------------------------------------------ Disk page
        Panel BuildDiskPage()
        {
            Panel body; FlowLayoutPanel actions;
            var page = MakePage(T("USB δίσκοι"), T("Δίσκοι και sticks περνάνε στο VM ως passthrough δίσκος — χωρίς πρόγραμμα μέσα στο VM."), out body, out actions);
            var refresh = MkBtn(T("↻  Ανανέωση"), "secondary", 140);
            refresh.Click += async (s, e) => await RefreshAll();
            actions.Controls.Add(refresh); busyLock.Add(refresh);

            dGrid = MakeGrid(T("Δεν βρέθηκαν USB δίσκοι.\nΣύνδεσε έναν δίσκο ή stick στον host — η λίστα ανανεώνεται μόνη της."));
            AddCol(dGrid, "num", "#", 22); AddCol(dGrid, "name", T("Δίσκος"), 150); AddCol(dGrid, "size", T("Μέγεθος"), 50);
            AddCol(dGrid, "status", T("Κατάσταση"), 80); AddCol(dGrid, "vm", "VM", 80);
            dGrid.SelectionChanged += (s, e) => { if (!suppress) UpdateDiskDetail(); };
            var list = ListCard(dGrid, T("Δίσκοι"), out dCount);

            TableLayoutPanel t;
            var detail = DetailCard(out t);
            Row(t, Cap(T("Επιλεγμένος δίσκος")));
            dName = Wrap("—", Theme.CardTitle, Theme.Text); Row(t, dName, 6, false);
            dInfo = Wrap("", Theme.Body, Theme.Muted); Row(t, dInfo, 4, false);
            dBadge = new Badge(); Row(t, dBadge, 10, false);
            dPersist = Wrap("", Theme.Small, Theme.Ok); Row(t, dPersist, 10, false);
            Row(t, Sep(), 18);
            Row(t, Cap(T("Virtual machine")), 18);
            dVm = MkCombo(); Row(t, dVm, 8);
            dVm.SelectedIndexChanged += (s, e) => { if (!suppress) UpdateDiskDetail(); };
            dAttach = MkBtn(T("Σύνδεση στο VM"), "primary"); Row(t, dAttach, 14);
            dReattach = MkBtn(T("Επανασύνδεση"), "primary"); Row(t, dReattach, 14);
            dDetach = MkBtn(T("Αποσύνδεση από VM"), "danger"); Row(t, dDetach, 14);
            dOnline = MkBtn(T("Επαναφορά online στον host"), "secondary"); Row(t, dOnline, 8);
            dForget = MkBtn(T("Ξέχνα την ανάθεση"), "secondary"); Row(t, dForget, 8);
            dRemovable = Wrap(T("Τα Windows δεν επιτρέπουν passthrough σε αφαιρούμενα USB sticks. Μοιράσου το μέσω USB/IP."), Theme.Small, Theme.Warn);
            Row(t, dRemovable, 12, false);
            dGoUsb = MkBtn(T("Άνοιγμα USB/IP"), "primary"); Row(t, dGoUsb, 8);
            dGoUsb.Click += (s, e) => ShowPage(pages[1], navs[1]);
            Row(t, Sep(), 22);
            Row(t, Wrap(T("Ο δίσκος γίνεται offline στον host και μπαίνει στο VM ως SCSI δίσκος — το VM μπορεί να τρέχει. ") +
                        T("Η ανάθεση αποθηκεύεται με βάση το serial του δίσκου, οπότε επανέρχεται και αν αλλάξει η αρίθμηση μετά από reboot. ") +
                        T("Αποσύνδεσε πάντα από εδώ, αλλιώς θα ξαναμπεί."), Theme.Small, Theme.Muted), 16, false);

            dAttach.Click += async (s, e) =>
            {
                var d = SelDisk(); var vm = dVm.SelectedItem as VmInfo;
                if (d == null || vm == null || d.Missing) return;
                if (!Ask(T("Ο δίσκος «") + d.Name + T("» θα γίνει offline στον host και θα δοθεί στο VM «") + vm.Name + T("».\n\nΣυνέχεια;"))) return;
                bool ok = await RunBusy(T("Σύνδεση δίσκου #") + d.Number + T(" στο ") + vm.Name + "…", () =>
                {
                    Backend.AttachDisk(d.Number, vm.Name);
                    SaveAssignment(d, vm.Name);
                }, T("Ο δίσκος #") + d.Number + T(" συνδέθηκε στο ") + vm.Name);
                if (ok) await RefreshAll(null);
            };
            dReattach.Click += async (s, e) =>
            {
                var d = SelDisk(); if (d == null || d.Saved == null) return;
                string summary = null; List<RestoreItem> items = null;
                bool ok = await RunBusy(T("Επανασύνδεση στο ") + d.Saved + "…", () => { summary = Restorer.Run(false, new[] { d.Key }, out items); }, null);
                if (ok) { LogItems(items); SetStatus(T("Επαναφορά: ") + summary, "ok"); await RefreshAll(null); }
            };
            dDetach.Click += async (s, e) =>
            {
                var d = SelDisk(); if (d == null || d.VM == null) return;
                if (!Ask(T("Αποσύνδεση του «") + d.Name + T("» από το VM «") + d.VM + T("»;\n\nΚάνε πρώτα eject / offline μέσα στο VM για να μη χαθούν δεδομένα."), true)) return;
                bool ok = await RunBusy(T("Αποσύνδεση δίσκου #") + d.Number + "…", () =>
                {
                    Backend.DetachDisk(d.Number);
                    ForgetAssignment(d.Key);
                }, T("Ο δίσκος #") + d.Number + T(" γύρισε στον host"));
                if (ok) await RefreshAll(null);
            };
            dOnline.Click += async (s, e) =>
            {
                var d = SelDisk(); if (d == null || d.Missing) return;
                bool ok = await RunBusy(T("Online δίσκου #") + d.Number + "…", () =>
                {
                    Backend.DetachDisk(d.Number);
                    ForgetAssignment(d.Key);
                }, T("Ο δίσκος #") + d.Number + T(" είναι online στον host"));
                if (ok) await RefreshAll(null);
            };
            dForget.Click += async (s, e) =>
            {
                var d = SelDisk(); if (d == null || d.Saved == null) return;
                if (!Ask(T("Να ξεχαστεί η ανάθεση του «") + d.Name + T("» στο «") + d.Saved + T("»;\n\nΔεν θα ξαναμπαίνει αυτόματα στο VM."))) return;
                bool ok = await RunBusy("…", () => ForgetAssignment(d.Key), T("Ξεχάστηκε η ανάθεση: ") + d.Name);
                if (ok) await RefreshAll(null);
            };

            body.Controls.Add(Split(list, detail));
            return page;
        }

        void SaveAssignment(DiskInfo d, string vm)
        {
            Store.Update(c =>
            {
                var a = c.Disks.FirstOrDefault(z => z.Key == d.Key);
                if (a == null) { a = new Assignment { Key = d.Key, Since = DateTime.Now.ToString("s") }; c.Disks.Add(a); }
                a.UniqueId = d.UniqueId; a.Serial = d.Serial; a.Size = d.Size; a.Name = d.Name; a.VM = vm; a.LastNumber = d.Number;
                return true;
            });
        }

        void ForgetAssignment(string key)
        {
            Store.Update(c => c.Disks.RemoveAll(z => z.Key == key) > 0);
        }

        DiskInfo SelDisk() { return dGrid.SelectedRows.Count > 0 ? dGrid.SelectedRows[0].Tag as DiskInfo : null; }

        static void DiskState(DiskInfo d, out string text, out string kind)
        {
            if (d.Missing) { text = T("Λείπει"); kind = "muted"; }
            else if (d.IsSystem) { text = T("Σύστημα"); kind = "danger"; }
            else if (d.Removable && d.VM == null) { text = T("Αφαιρούμενο"); kind = "warn"; }
            else if (d.VM != null) { text = T("Σε VM"); kind = "info"; }
            else if (d.Saved != null) { text = T("Εκκρεμεί"); kind = "warn"; }
            else if (d.Offline) { text = "Offline"; kind = "warn"; }
            else { text = T("Στον host"); kind = "muted"; }
        }

        void FillDiskGrid()
        {
            var cur = SelDisk(); string keep = cur != null ? cur.Key : null;
            suppress = true;
            dGrid.Rows.Clear();
            DataGridViewRow sel = null;
            foreach (var d in disks)
            {
                string st, kind; DiskState(d, out st, out kind);
                int i = dGrid.Rows.Add(d.Missing ? "—" : d.Number.ToString(), d.Name, Backend.SizeText(d.Size), st, d.VM ?? (d.Saved != null ? d.Saved + T("  (αποθ.)") : "—"));
                var row = dGrid.Rows[i]; row.Tag = d; row.Cells["status"].Tag = kind;
                if (d.Missing) row.DefaultCellStyle.ForeColor = Theme.Muted;
                if (keep != null && keep == d.Key) sel = row;
            }
            dGrid.ClearSelection();
            if (sel == null && dGrid.Rows.Count > 0) sel = dGrid.Rows[0];
            if (sel != null) { sel.Selected = true; dGrid.CurrentCell = sel.Cells[1]; }
            suppress = false;
            dCount.Text = T("Δίσκοι  ·  ") + disks.Count(x => !x.Missing) + (disks.Any(x => x.Missing) ? "   (+" + disks.Count(x => x.Missing) + T(" εκτός)") : "");
            dGrid.Invalidate();
            UpdateDiskDetail();
        }

        void UpdateDiskDetail()
        {
            var d = SelDisk();
            foreach (var b in new[] { dAttach, dDetach, dOnline, dReattach, dForget, dGoUsb }) b.Visible = false;
            dPersist.Visible = false; dRemovable.Visible = false;
            if (d == null)
            {
                dName.Text = T("Δεν έχει επιλεγεί δίσκος"); dInfo.Text = T("Διάλεξε έναν δίσκο από τη λίστα.");
                dBadge.Visible = false; dAttach.Visible = true; dAttach.Enabled = false; dVm.Enabled = false;
                return;
            }
            string st, kind; DiskState(d, out st, out kind);
            dName.Text = d.Name;
            dInfo.Text = (d.Missing ? T("Δεν είναι συνδεδεμένος στον host") : T("Δίσκος #") + d.Number) + "  ·  " + Backend.SizeText(d.Size) +
                         (string.IsNullOrEmpty(d.Serial) ? "" : "  ·  SN " + d.Serial);
            dBadge.Visible = true;
            dBadge.Set(d.VM != null ? T("Στο VM: ") + d.VM : d.Saved != null ? st + " — " + d.Saved : st, kind);

            if (d.Saved != null)
            {
                dPersist.Visible = true;
                if (d.Missing) { dPersist.Text = T("Αποθηκευμένη ανάθεση στο «") + d.Saved + T("». Μόλις ξαναμπεί ο δίσκος, θα συνδεθεί αυτόματα."); dPersist.ForeColor = Theme.Muted; }
                else if (bootTask) { dPersist.Text = T("✓  Μόνιμη ανάθεση — επανέρχεται μετά από επανεκκίνηση ή διακοπή ρεύματος."); dPersist.ForeColor = Theme.Ok; }
                else { dPersist.Text = T("Η επαναφορά μετά από επανεκκίνηση είναι κλειστή (Ρυθμίσεις)."); dPersist.ForeColor = Theme.Warn; }
            }

            SelectVm(dVm, d.VM ?? d.Saved);

            if (d.Missing) { dVm.Enabled = false; dForget.Visible = true; return; }
            if (d.IsSystem) { dVm.Enabled = false; dAttach.Visible = true; dAttach.Enabled = false; return; }
            if (d.Removable && d.VM == null)
            {
                dVm.Enabled = false; dRemovable.Visible = true; dGoUsb.Visible = true;
                if (d.Saved != null) dForget.Visible = true;
                return;
            }
            if (d.VM != null)
            {
                dVm.Enabled = false; dDetach.Visible = true; dDetach.Text = T("Αποσύνδεση από ") + d.VM;
                return;
            }
            if (d.Saved != null)
            {
                dVm.Enabled = false; dReattach.Visible = true; dReattach.Text = T("Επανασύνδεση στο ") + d.Saved; dForget.Visible = true;
                return;
            }
            var vm = dVm.SelectedItem as VmInfo;
            dVm.Enabled = vms.Count > 0; dAttach.Visible = true; dAttach.Enabled = vm != null;
            dAttach.Text = vm != null ? T("Σύνδεση στο ") + vm.Name : T("Σύνδεση στο VM");
            dOnline.Visible = d.Offline;
        }

        void SelectVm(ComboBox cb, string name)
        {
            if (name == null) return;
            int idx = vms.FindIndex(v => v.Name == name);
            if (idx < 0 || cb.SelectedIndex == idx) return;
            suppress = true; cb.SelectedIndex = idx; suppress = false;
        }

        // ------------------------------------------------ USB/IP page
        Panel BuildUsbPage()
        {
            Panel body; FlowLayoutPanel actions;
            var page = MakePage(T("Συσκευές USB/IP"), T("Dongles, Zigbee, serial και ό,τι άλλο — μέσω δικτύου με usbipd-win (TCP 3240)."), out body, out actions);
            var refresh = MkBtn(T("↻  Ανανέωση"), "secondary", 140);
            refresh.Click += async (s, e) => await RefreshAll();
            actions.Controls.Add(refresh); busyLock.Add(refresh);

            uGrid = MakeGrid(T("Δεν βρέθηκαν USB συσκευές."));
            AddCol(uGrid, "bus", "BusId", 26); AddCol(uGrid, "name", T("Συσκευή"), 135); AddCol(uGrid, "vid", "VID:PID", 60);
            AddCol(uGrid, "status", T("Κατάσταση"), 105); AddCol(uGrid, "client", "Client", 50);
            uGrid.SelectionChanged += (s, e) => { if (!suppress) UpdateUsbDetail(); };
            var list = ListCard(uGrid, T("Συσκευές"), out uCount);

            TableLayoutPanel t;
            var detail = DetailCard(out t);

            uMissing = Wrap(T("Το usbipd-win δεν είναι εγκατεστημένο. Χρειάζεται για να μοιράζονται USB συσκευές στα VMs."), Theme.Body, Theme.Warn);
            Row(t, uMissing, 0, false);
            uInstall = MkBtn(T("Εγκατάσταση usbipd-win"), "primary"); Row(t, uInstall, 12);

            Row(t, Cap(T("Επιλεγμένη συσκευή")), 0);
            uName = Wrap("—", Theme.CardTitle, Theme.Text); Row(t, uName, 6, false);
            uInfo = Wrap("", Theme.Body, Theme.Muted); Row(t, uInfo, 4, false);
            uBadge = new Badge(); Row(t, uBadge, 10, false);
            uHint = Wrap(T("Είναι δίσκος. Αν στη σελίδα «USB δίσκοι» φαίνεται ως «Αφαιρούμενο», το USB/IP είναι ο σωστός τρόπος — αλλιώς το passthrough είναι πιο γρήγορο και δεν θέλει client."), Theme.Small, Theme.Warn);
            Row(t, uHint, 10, false);

            uShare = MkBtn("Share", "primary"); Row(t, uShare, 14);
            uForce = new CheckBox { Text = T("Force — για συσκευές που κρατάει ο host (π.χ. HID)"), AutoSize = true, Font = Theme.Small, ForeColor = Theme.Muted };
            Row(t, uForce, 8, false);
            uUnshare = MkBtn("Unshare", "secondary"); Row(t, uUnshare, 14);
            uKick = MkBtn(T("Αποσύνδεση client"), "secondary"); Row(t, uKick, 8);

            Row(t, Sep(), 22);
            Row(t, Cap(T("Σύνδεση από VM")), 18);
            uVm = MkCombo(); Row(t, uVm, 8);
            uVmIp = new TextBox { Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle };
            uHost = MkCombo(true);
            Row(t, Two(Stack(Cap(T("IP του VM")), uVmIp), Stack(Cap(T("IP του host")), uHost)), 12);

            uWin = MkToggle(T("Windows guest")); uLin = MkToggle(T("Linux guest"));
            uWin.Checked = true; StyleToggle(uWin); StyleToggle(uLin);
            Row(t, Two(uWin, uLin), 12);
            uAuto = MkBtn(T("Αυτόματη σύνδεση στο VM"), "primary"); Row(t, uAuto, 12);
            Row(t, Wrap(T("Εγκαθιστά το client στο VM αν λείπει, συνδέει τη συσκευή και τη ρυθμίζει να ξανασυνδέεται σε κάθε εκκίνηση. Ή χρησιμοποίησε τις εντολές από κάτω."), Theme.Small, Theme.Muted), 6, false);

            uCmd = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = Theme.Mono,
                Height = 200, BackColor = Color.FromArgb(17, 24, 39), ForeColor = Color.FromArgb(229, 231, 235), BorderStyle = BorderStyle.None
            };
            Row(t, uCmd, 12);
            uCopy = MkBtn(T("Αντιγραφή εντολών"), "secondary");
            uFw = MkBtn(T("Firewall μόνο γι' αυτό το VM"), "secondary");
            Row(t, Two(uCopy, uFw), 6);
            Row(t, Wrap(T("Το Share μένει και μετά από reboot του host (το κρατάει το usbipd). ") +
                        T("Το BusId αντιστοιχεί στη θύρα USB — αν αλλάξεις θύρα, κάνε ξανά Share."), Theme.Small, Theme.Muted), 18, false);

            uVm.SelectedIndexChanged += (s, e) => { if (suppress) return; ApplyVmIp(); RegenCommands(); };
            uHost.TextChanged += (s, e) => { if (!suppress) RegenCommands(); };
            uWin.CheckedChanged += (s, e) => { StyleToggle(uWin); StyleToggle(uLin); RegenCommands(); };

            uInstall.Click += async (s, e) =>
            {
                if (!Ask(T("Εγκατάσταση του usbipd-win (dorssel.usbipd-win) μέσω winget;"))) return;
                bool viaWinget = true; string output = null;
                if (await RunBusy(T("Εγκατάσταση usbipd-win…"), () => { viaWinget = Backend.InstallUsbipd(out output); }, null))
                {
                    if (!string.IsNullOrWhiteSpace(output)) Log(output.Trim());
                    if (!viaWinget)
                    {
                        Process.Start("https://github.com/dorssel/usbipd-win/releases/latest");
                        Info(T("Δεν βρέθηκε winget. Άνοιξε η σελίδα λήψης — τρέξε το .msi και μετά πάτα «Ανανέωση»."));
                    }
                    else Log(T("Εγκαταστάθηκε το usbipd-win"));
                    await RefreshAll(null);
                }
            };
            uShare.Click += async (s, e) =>
            {
                var d = SelDev(); if (d == null || !d.Connected) return;
                if (uForce.Checked && !Ask(T("Με το Force η συσκευή παύει να λειτουργεί στον host μέχρι να γίνει Unshare.\n\nΣυνέχεια;"))) return;
                bool f = uForce.Checked;
                if (await RunBusy("Share " + d.BusId + "…", () => Backend.Bind(d.BusId, f), "Shared: " + d.Desc + " [" + d.BusId + "]"))
                { uForce.Checked = false; await RefreshAll(null); }
            };
            uUnshare.Click += async (s, e) =>
            {
                var d = SelDev(); if (d == null) return;
                if (d.Client != null && !Ask(T("Η συσκευή είναι σε χρήση από ") + d.Client + T(". Unshare τώρα;"), true)) return;
                if (await RunBusy("Unshare…", () => Backend.Unbind(d), "Unshared: " + d.Desc))
                    await RefreshAll(null);
            };
            uKick.Click += async (s, e) =>
            {
                var d = SelDev(); if (d == null || d.Client == null) return;
                if (!Ask(T("Αποσύνδεση του client ") + d.Client + T(" από τη συσκευή;"), true)) return;
                if (await RunBusy(T("Αποσύνδεση client…"), () => Backend.Detach(d.BusId), T("Αποσυνδέθηκε ο client ") + d.Client))
                    await RefreshAll(null);
            };
            uAuto.Click += async (s, e) => await AutoConnect();
            uCopy.Click += (s, e) =>
            {
                if (string.IsNullOrEmpty(uCmd.Text)) return;
                Clipboard.SetText(uCmd.Text); SetStatus(T("Οι εντολές αντιγράφηκαν"), "ok");
            };
            uFw.Click += async (s, e) =>
            {
                IPAddress ip;
                string ipText = uVmIp.Text.Trim();
                if (!IPAddress.TryParse(ipText, out ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                { Info(T("Βάλε έγκυρο IPv4 του VM.")); return; }
                var vm = uVm.SelectedItem as VmInfo; string vmName = vm != null ? vm.Name : "VM";
                if (!Ask(T("Θα δημιουργηθεί inbound rule που επιτρέπει TCP 3240 μόνο από ") + ipText + " (" + vmName + T(").\n\nΣυνέχεια;"))) return;
                string res = null;
                if (await RunBusy("Firewall…", () => { res = Backend.Firewall(vmName, ipText); }, null))
                {
                    foreach (var line in (res ?? "").Split('\n')) if (line.Trim().Length > 0) Log(line.Trim());
                    SetStatus(T("Firewall: OK — δες την καταγραφή"), "ok");
                }
            };

            body.Controls.Add(Split(list, detail));
            return page;
        }

        static RadioButton MkToggle(string text)
        {
            var r = new RadioButton
            {
                Text = text, Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleCenter,
                Height = 36, Font = Theme.BodyBold, Cursor = Cursors.Hand, UseVisualStyleBackColor = false
            };
            r.FlatAppearance.BorderSize = 1;
            return r;
        }

        static void StyleToggle(RadioButton r)
        {
            r.BackColor = r.Checked ? Theme.AccentSoft : Color.White;
            r.ForeColor = r.Checked ? Theme.AccentHover : Theme.Muted;
            r.FlatAppearance.BorderColor = r.Checked ? Theme.Accent : Color.FromArgb(209, 213, 219);
            r.FlatAppearance.CheckedBackColor = Theme.AccentSoft;
            r.FlatAppearance.MouseOverBackColor = r.Checked ? Theme.AccentSoft : Theme.Hover;
        }

        UsbDev SelDev() { return uGrid.SelectedRows.Count > 0 ? uGrid.SelectedRows[0].Tag as UsbDev : null; }

        static void DevState(UsbDev d, out string text, out string kind)
        {
            if (d.Client != null) { text = T("Σε χρήση"); kind = "ok"; }
            else if (d.Shared && !d.Connected) { text = T("Εκτός πρίζας"); kind = "muted"; }
            else if (d.Shared) { text = "Shared"; kind = "info"; }
            else { text = T("Μη shared"); kind = "muted"; }
        }

        void FillUsbGrid()
        {
            var cur = SelDev();
            string keep = cur != null ? (cur.BusId ?? cur.Guid) : null;
            suppress = true;
            uGrid.Rows.Clear();
            DataGridViewRow sel = null;
            foreach (var d in devs.OrderBy(x => x.Connected ? 0 : 1).ThenBy(x => x.BusId))
            {
                string st, kind; DevState(d, out st, out kind);
                int i = uGrid.Rows.Add(d.BusId ?? "—", d.Desc, d.VidPid, st, d.Client ?? "");
                var row = uGrid.Rows[i]; row.Tag = d; row.Cells["status"].Tag = kind;
                if (!d.Connected) row.DefaultCellStyle.ForeColor = Theme.Muted;
                if (keep != null && keep == (d.BusId ?? d.Guid)) sel = row;
            }
            uGrid.ClearSelection();
            if (sel == null && uGrid.Rows.Count > 0) sel = uGrid.Rows[0];
            if (sel != null) { sel.Selected = true; uGrid.CurrentCell = sel.Cells[1]; }
            uGrid.Tag = usbipdOk ? T("Δεν βρέθηκαν USB συσκευές.") : T("Χρειάζεται το usbipd-win.\nΠάτα «Εγκατάσταση usbipd-win» δεξιά.");
            suppress = false;
            uCount.Text = T("Συσκευές  ·  ") + devs.Count;
            uGrid.Invalidate();
            UpdateUsbDetail();
        }

        void UpdateUsbDetail()
        {
            uMissing.Visible = !usbipdOk; uInstall.Visible = !usbipdOk;
            var d = SelDev();
            if (d == null)
            {
                uName.Text = usbipdOk ? T("Δεν έχει επιλεγεί συσκευή") : "—";
                uInfo.Text = usbipdOk ? T("Διάλεξε μια συσκευή από τη λίστα.") : "";
                uBadge.Visible = false; uHint.Visible = false;
                uShare.Visible = true; uShare.Enabled = false; uForce.Visible = false; uUnshare.Visible = false; uKick.Visible = false;
                RegenCommands(); return;
            }
            string st, kind; DevState(d, out st, out kind);
            uName.Text = d.Desc;
            uInfo.Text = "BusId " + (d.BusId ?? "—") + (string.IsNullOrEmpty(d.VidPid) ? "" : "  ·  VID:PID " + d.VidPid);
            uBadge.Visible = true;
            uBadge.Set(d.Client != null ? T("Σε χρήση από ") + d.Client : st, kind);
            uHint.Visible = d.Storage && !d.Shared;
            uShare.Visible = !d.Shared; uShare.Enabled = d.Connected; uForce.Visible = !d.Shared && d.Connected;
            uUnshare.Visible = d.Shared;
            uKick.Visible = d.Client != null;
            RegenCommands();
        }

        async Task AutoConnect()
        {
            var d = SelDev(); var vm = uVm.SelectedItem as VmInfo;
            if (d == null || !d.Connected || vm == null) return;
            if (vm.State != "Running") { Info(T("Το VM πρέπει να τρέχει.")); return; }
            string host = uHost.Text.Trim(); string ipText = uVmIp.Text.Trim();
            IPAddress ip; bool ipOk = IPAddress.TryParse(ipText, out ip) && ip.AddressFamily == AddressFamily.InterNetwork;
            if (host.Length == 0) { Info(T("Διάλεξε ή γράψε το IP του host.")); return; }
            bool win = uWin.Checked;
            if (!win && !ipOk) { Info(T("Βάλε έγκυρο IPv4 του VM.")); return; }

            string user, pass = null;
            if (win)
            {
                if (!AskCredentials(F("Στοιχεία διαχειριστή του VM {0}", vm.Name), true, out user, out pass)) return;
                if (!Ask(F("Το usbip-win2 θα κατέβει από το GitHub και θα εγκατασταθεί στο {0} (αν λείπει). Θα ανοίξει και η TCP 3240 στο firewall μόνο για το IP του VM.\n\nΣυνέχεια;", vm.Name))) return;
            }
            else
            {
                if (!AskCredentials(T("Χρήστης SSH στο Linux VM"), false, out user, out pass)) return;
            }

            if (!d.Shared)
            {
                if (!await RunBusy("Share " + d.BusId + "…", () => Backend.Bind(d.BusId, false), "Shared: " + d.Desc + " [" + d.BusId + "]")) return;
            }
            if (ipOk)
            {
                string fw = null;
                if (await RunBusy("Firewall…", () => { fw = Backend.Firewall(vm.Name, ipText); }, null, false))
                    foreach (var line in (fw ?? "").Split('\n')) if (line.Trim().Length > 0) Log(line.Trim());
            }

            if (win)
            {
                string res = null; string u = user, p = pass, b = d.BusId, vn = vm.Name;
                bool ok = await RunBusy(F("Σύνδεση στο {0}…", vn), () => { res = Backend.AutoConnectWindows(vn, u, p, host, b); }, null);
                pass = null; p = null;
                if (ok)
                {
                    foreach (var line in (res ?? "").Split('\n')) if (line.Trim().Length > 0) Log(Backend.MapCodes(line.Trim()));
                    SetStatus(T("Η συσκευή συνδέθηκε στο VM και θα ξανασυνδέεται σε κάθε εκκίνηση"), "ok");
                }
            }
            else
            {
                string b64 = Backend.LinuxScript(host, d.BusId);
                Info(F("Θα ανοίξει παράθυρο SSH προς {0}. Βάλε τον κωδικό του χρήστη και, αν ζητηθεί, του sudo.", user + "@" + ipText));
                try
                {
                    string ssh = "ssh -t -o StrictHostKeyChecking=accept-new " + user + "@" + ipText + " \"echo " + b64 + " | base64 -d | sudo bash\"";
                    Process.Start(new ProcessStartInfo("cmd.exe", "/k " + ssh) { UseShellExecute = true });
                    Log("SSH → " + user + "@" + ipText + " (" + d.BusId + ")");
                }
                catch (Exception ex) { Info(ex.Message); }
            }
            await RefreshAll(null);
        }

        bool AskCredentials(string title, bool withPassword, out string user, out string pass)
        {
            user = null; pass = null;
            using (var f = new Form
            {
                Text = "HV USB Manager", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, ClientSize = new Size(420, withPassword ? 250 : 190),
                BackColor = Color.White, Font = Theme.Body
            })
            {
                var lt = new Label { Text = title, Font = Theme.BodyBold, AutoSize = false, Location = new Point(20, 16), Size = new Size(380, 24) };
                var ln = new Label { Text = withPassword ? T("Χρειάζονται τα στοιχεία ενός διαχειριστή μέσα στο VM. Δεν αποθηκεύονται.") : "",
                                     ForeColor = Theme.Muted, Font = Theme.Small, AutoSize = false, Location = new Point(20, 42), Size = new Size(380, 34) };
                var lu = new Label { Text = T("Χρήστης"), AutoSize = true, Location = new Point(20, withPassword ? 82 : 52) };
                var tu = new TextBox { Location = new Point(20, withPassword ? 102 : 72), Width = 380, BorderStyle = BorderStyle.FixedSingle };
                var lp = new Label { Text = T("Κωδικός"), AutoSize = true, Location = new Point(20, 136), Visible = withPassword };
                var tp = new TextBox { Location = new Point(20, 156), Width = 380, UseSystemPasswordChar = true, BorderStyle = BorderStyle.FixedSingle, Visible = withPassword };
                int by = withPassword ? 200 : 132;
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(224, by), Size = new Size(84, 32) };
                var cancel = new Button { Text = T("Άκυρο"), DialogResult = DialogResult.Cancel, Location = new Point(316, by), Size = new Size(84, 32) };
                f.Controls.AddRange(new Control[] { lt, ln, lu, tu, lp, tp, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                if (f.ShowDialog(this) != DialogResult.OK || tu.Text.Trim().Length == 0) return false;
                user = tu.Text.Trim(); pass = tp.Text;
                return true;
            }
        }

        void ApplyVmIp()
        {
            var vm = uVm.SelectedItem as VmInfo;
            suppress = true;
            uVmIp.Text = vm != null && vm.IPs.Count > 0 ? vm.IPs[0] : "";
            uHost.Text = Backend.BestHost(uVmIp.Text, hostIps);
            suppress = false;
        }

        void RegenCommands()
        {
            var d = SelDev();
            bool ready = usbipdOk && d != null && d.Connected;
            uCopy.Enabled = ready; uFw.Enabled = usbipdOk;
            var avm = uVm.SelectedItem as VmInfo;
            uAuto.Enabled = ready && avm != null;
            uAuto.Text = avm != null ? F("Αυτόματη σύνδεση στο {0}", avm.Name) : T("Αυτόματη σύνδεση στο VM");
            if (!usbipdOk || d == null) { uCmd.Text = ""; return; }
            if (!d.Connected) { uCmd.Text = T("Η συσκευή δεν είναι συνδεδεμένη στον host αυτή τη στιγμή."); return; }
            string host = uHost.Text.Trim();
            if (host.Length == 0) { uCmd.Text = T("Διάλεξε ή γράψε το IP του host."); uCopy.Enabled = false; return; }
            uCmd.Text = Backend.GuestCommands(uWin.Checked, d, host);
        }

        // ------------------------------------------------ Settings page
        Card SettingsCard(string title, string subtitle, out TableLayoutPanel t)
        {
            var c = new Card { Dock = DockStyle.Top, Padding = new Padding(26, 22, 26, 22) };
            t = NewColumn(); t.Dock = DockStyle.Top;
            Row(t, new Label { Text = title, Font = Theme.CardTitle, ForeColor = Theme.Text, AutoSize = true }, 0, false);
            if (subtitle != null) Row(t, Wrap(subtitle, Theme.Body, Theme.Muted), 4, false);
            var tt = t;
            HookWrap(t, 90);
            t.SizeChanged += (s, e) => { c.Height = tt.Height + c.Padding.Vertical; };
            c.Controls.Add(t);
            busyLock.Add(t);
            return c;
        }

        Control SettingRow(string title, string sub, Toggle tg)
        {
            var t = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.White };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var left = NewColumn();
            Row(left, new Label { Text = title, Font = Theme.BodyBold, ForeColor = Theme.Text, AutoSize = true }, 0, false);
            Row(left, Wrap(sub, Theme.Small, Theme.Muted), 3, false);
            left.Anchor = AnchorStyles.Left | AnchorStyles.Right; left.Margin = Padding.Empty;
            tg.Anchor = AnchorStyles.Right | AnchorStyles.Top; tg.Margin = new Padding(20, 4, 0, 0);
            t.Controls.Add(left, 0, 0); t.Controls.Add(tg, 1, 0);
            return t;
        }

        Panel BuildSettingsPage()
        {
            Panel body; FlowLayoutPanel actions;
            var page = MakePage(T("Ρυθμίσεις"), T("Εκκίνηση με τα Windows και μόνιμες αναθέσεις δίσκων."), out body, out actions);
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg };
            body.Controls.Add(scroll);

            // --- Γλώσσα
            TableLayoutPanel t0;
            var c0 = SettingsCard(T("Γλώσσα"), null, out t0);
            sLang = MkCombo();
            sLang.Items.Add(T("Αυτόματα (γλώσσα των Windows)"));
            foreach (var n in Lang.Names) sLang.Items.Add(n);
            sLang.Width = 320; sLang.MaxDropDownItems = 20;
            Row(t0, sLang, 14, false);
            Row(t0, Wrap(T("Για άλλη γλώσσα: συμπλήρωσε το template.json, άλλαξε code και name και αποθήκευσέ το ως <code>.json στον ίδιο φάκελο. Μετά άνοιξε ξανά το πρόγραμμα."), Theme.Small, Theme.Muted), 14, false);
            var exportTpl = MkBtn(T("Εξαγωγή προτύπου μετάφρασης"), "secondary", 280);
            Row(t0, exportTpl, 10, false);
            exportTpl.Click += (s, e) =>
            {
                try
                {
                    var path = Lang.ExportTemplate();
                    Log(path);
                    Process.Start("explorer.exe", "/select,\"" + path + "\"");
                }
                catch (Exception ex) { Info(ex.Message); }
            };
            sLang.SelectedIndexChanged += (s, e) =>
            {
                if (suppress || sLang.SelectedIndex < 0) return;
                string code = sLang.SelectedIndex == 0 ? "auto" : Lang.Codes[sLang.SelectedIndex - 1];
                string cur = string.IsNullOrEmpty(cfg.Language) ? "auto" : cfg.Language;
                if (code == cur) return;
                cfg = Store.Update(c => { c.Language = code; return true; });
                Rebuild = true; exiting = true;
                BeginInvoke((Action)Close);
            };

            // --- Εκκίνηση
            TableLayoutPanel t1;
            var c1 = SettingsCard(T("Εκκίνηση"), null, out t1);
            tLogon = new Toggle(); tTray = new Toggle();
            Row(t1, SettingRow(T("Εκκίνηση με τα Windows"),
                T("Ανοίγει κρυμμένο στο tray όταν κάνεις login, χωρίς ερώτηση UAC (scheduled task με αυξημένα δικαιώματα)."), tLogon), 18);
            Row(t1, Sep(), 16);
            Row(t1, SettingRow(T("Κλείσιμο στο tray"),
                T("Το Χ κρύβει το παράθυρο· το πρόγραμμα συνεχίζει να παρακολουθεί τα USB. Έξοδος από το εικονίδιο στο tray."), tTray), 16);

            // --- Επαναφορά
            TableLayoutPanel t2;
            var c2 = SettingsCard(T("Μόνιμες αναθέσεις δίσκων"), T("Ό,τι δίσκος είναι περασμένος σε VM αποθηκεύεται με βάση το serial του και ξαναμπαίνει στο ίδιο VM."), out t2);
            tBoot = new Toggle(); tReattach = new Toggle(); tStartVms = new Toggle();
            Row(t2, SettingRow(T("Επαναφορά μετά από επανεκκίνηση ή διακοπή ρεύματος"),
                T("Scheduled task ως SYSTEM, 1 λεπτό μετά την εκκίνηση — δουλεύει και χωρίς να κάνει κανείς login. Αν ένας δίσκος αργεί να εμφανιστεί, ξαναδοκιμάζει για ~2 λεπτά."), tBoot), 18);
            Row(t2, Sep(), 16);
            Row(t2, SettingRow(T("Αυτόματη επανασύνδεση όταν ξαναμπεί ο δίσκος"),
                T("Όσο τρέχει το πρόγραμμα (και στο tray): αν βγάλεις και ξαναβάλεις τον δίσκο, πάει μόνος του στο VM του."), tReattach), 16);
            Row(t2, Sep(), 16);
            Row(t2, SettingRow(T("Εκκίνηση VMs που έμειναν σβηστά"),
                T("Μετά την επαναφορά στην εκκίνηση, ξεκινά τα VMs αυτών των δίσκων αν έχουν Automatic Start Action αλλά δεν ξεκίνησαν (π.χ. επειδή έλειπε ο δίσκος)."), tStartVms), 16);
            Row(t2, Sep(), 16);
            sSaved = Wrap("", Theme.Body, Theme.Text); Row(t2, sSaved, 16, false);
            sLastRestore = Wrap("", Theme.Small, Theme.Muted); Row(t2, sLastRestore, 4, false);
            var restoreNow = MkBtn(T("Επαναφορά τώρα"), "primary", 170);
            var openLog = MkBtn(T("Άνοιγμα restore.log"), "secondary", 190);
            var btnRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.White, WrapContents = false };
            restoreNow.Margin = new Padding(0, 0, 10, 0); openLog.Margin = Padding.Empty;
            btnRow.Controls.Add(restoreNow); btnRow.Controls.Add(openLog);
            Row(t2, btnRow, 14, false);

            // --- Πληροφορίες
            TableLayoutPanel t3;
            var c3 = SettingsCard(T("Αρχεία"), null, out t3);
            sExePath = Wrap("", Theme.Small, Theme.Muted); Row(t3, sExePath, 10, false);
            var openDir = MkBtn(T("Άνοιγμα φακέλου ρυθμίσεων"), "secondary", 240);
            Row(t3, openDir, 12, false);

            // Dock=Top: το τελευταίο που προστίθεται πάει πάνω
            scroll.Controls.Add(c3);
            scroll.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 16, BackColor = Theme.Bg });
            scroll.Controls.Add(c2);
            scroll.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 16, BackColor = Theme.Bg });
            scroll.Controls.Add(c1);
            scroll.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 16, BackColor = Theme.Bg });
            scroll.Controls.Add(c0);

            // --- events
            tLogon.Toggled += async (s, e) =>
            {
                bool on = tLogon.Checked;
                string exe = on ? EnsureInstalled() : null;
                if (on && exe == null) { tLogon.Checked = false; return; }
                bool ok = await RunBusy(on ? T("Ενεργοποίηση εκκίνησης με τα Windows…") : T("Απενεργοποίηση…"),
                    () => Backend.SetLogonTask(on, exe), on ? T("Θα ξεκινά με τα Windows (tray)") : T("Δεν θα ξεκινά με τα Windows"));
                if (!ok) tLogon.Checked = !on; else logonTask = on;
                UpdateSettingsView();
            };
            tBoot.Toggled += async (s, e) =>
            {
                bool on = tBoot.Checked;
                string exe = on ? EnsureInstalled() : null;
                if (on && exe == null) { tBoot.Checked = false; return; }
                bool ok = await RunBusy(on ? T("Δημιουργία task επαναφοράς…") : T("Αφαίρεση task επαναφοράς…"),
                    () => Backend.SetBootTask(on, exe), on ? T("Οι αναθέσεις θα επανέρχονται μετά από επανεκκίνηση") : T("Η επαναφορά μετά από επανεκκίνηση απενεργοποιήθηκε"));
                if (!ok) tBoot.Checked = !on; else bootTask = on;
                UpdateSettingsView(); UpdateDiskDetail();
            };
            tTray.Toggled += (s, e) => { bool v = tTray.Checked; cfg = Store.Update(c => { c.CloseToTray = v; return true; }); Log(T("Κλείσιμο στο tray: ") + (v ? T("ναι") : T("όχι"))); };
            tReattach.Toggled += (s, e) => { bool v = tReattach.Checked; cfg = Store.Update(c => { c.AutoReattach = v; return true; }); Log(T("Αυτόματη επανασύνδεση: ") + (v ? T("ναι") : T("όχι"))); };
            tStartVms.Toggled += (s, e) => { bool v = tStartVms.Checked; cfg = Store.Update(c => { c.StartVms = v; return true; }); Log(T("Εκκίνηση σβηστών VMs: ") + (v ? T("ναι") : T("όχι"))); };
            restoreNow.Click += async (s, e) => await RestoreNow();
            openLog.Click += (s, e) =>
            {
                if (File.Exists(Store.LogPath)) Process.Start("notepad.exe", "\"" + Store.LogPath + "\"");
                else Info(T("Δεν υπάρχει ακόμα restore.log — γράφεται όταν τρέξει η επαναφορά στην εκκίνηση."));
            };
            openDir.Click += (s, e) => { Directory.CreateDirectory(Store.Dir); Process.Start("explorer.exe", "\"" + Store.Dir + "\""); };
            return page;
        }

        void UpdateSettingsView()
        {
            tLogon.Checked = logonTask; tBoot.Checked = bootTask;
            tTray.Checked = cfg.CloseToTray; tReattach.Checked = cfg.AutoReattach; tStartVms.Checked = cfg.StartVms;
            int li = string.IsNullOrEmpty(cfg.Language) || cfg.Language == "auto" ? 0 : Lang.Codes.IndexOf(cfg.Language) + 1;
            if (li < 0) li = 0;
            if (sLang.SelectedIndex != li) { suppress = true; sLang.SelectedIndex = li; suppress = false; }
            int n = cfg.Disks.Count;
            sSaved.Text = n == 0 ? T("Δεν υπάρχουν αποθηκευμένες αναθέσεις ακόμα.") :
                T("Αποθηκευμένες αναθέσεις: ") + string.Join(",  ", cfg.Disks.Select(a => a.Name + " → " + a.VM));
            sLastRestore.Text = T("Τελευταία επαναφορά: ") + (cfg.LastRestore ?? "—");
            sExePath.Text = T("Πρόγραμμα:  ") + Application.ExecutablePath + T("\nΡυθμίσεις:  ") + Store.ConfigPath + T("\nLog εκκίνησης:  ") + Store.LogPath;
        }

        // Τα tasks τρέχουν με αυξημένα δικαιώματα — το exe πρέπει να είναι σε φάκελο που δεν αλλάζουν απλοί χρήστες.
        string EnsureInstalled()
        {
            string cur = Application.ExecutablePath;
            string pfDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "HVUsbManager");
            string target = Path.Combine(pfDir, "HVUsbManager.exe");
            if (Backend.Demo || string.Equals(Path.GetFullPath(cur), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return cur;
            var r = MessageBox.Show(this,
                T("Το scheduled task θα τρέχει το πρόγραμμα με δικαιώματα Administrator/SYSTEM.\n") +
                T("Για ασφάλεια πρέπει να βρίσκεται σε φάκελο που δεν αλλάζουν απλοί χρήστες.\n\n") +
                T("Να αντιγραφεί στο:\n") + target + T(" ;\n\n(Ναι = συνιστάται · Όχι = χρήση από την τρέχουσα θέση)"),
                "HV USB Manager", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return null;
            if (r == DialogResult.No) return cur;
            try
            {
                Directory.CreateDirectory(pfDir);
                File.Copy(cur, target, true);
                Log(T("Αντιγράφηκε στο ") + target);
                return target;
            }
            catch (Exception ex)
            {
                Info(T("Δεν έγινε η αντιγραφή: ") + ex.Message + T("\n\nΘα χρησιμοποιηθεί η τρέχουσα θέση."));
                return cur;
            }
        }

        async Task RestoreNow()
        {
            string summary = null; List<RestoreItem> items = null;
            bool ok = await RunBusy(T("Επαναφορά αναθέσεων…"), () => { summary = Restorer.Run(false, null, out items); }, null);
            if (ok)
            {
                LogItems(items);
                SetStatus(T("Επαναφορά: ") + summary, "ok");
                await RefreshAll(null);
            }
        }

        // ------------------------------------------------ Log page
        Panel BuildLogPage()
        {
            Panel body; FlowLayoutPanel actions;
            var page = MakePage(T("Καταγραφή"), T("Ό,τι έγινε σε αυτή τη συνεδρία. Η επαναφορά στην εκκίνηση γράφει στο restore.log."), out body, out actions);
            var clear = MkBtn(T("Καθαρισμός"), "secondary", 130);
            actions.Controls.Add(clear);
            var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(16) };
            logBox = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.None, Font = Theme.Mono, BackColor = Color.White
            };
            clear.Click += (s, e) => logBox.Clear();
            card.Controls.Add(logBox);
            body.Controls.Add(card);
            return page;
        }

        // ------------------------------------------------ Refresh / auto-reattach / busy
        async Task RefreshAll(string okText = "")
        {
            Snapshot snap = null; List<UsbDev> u = null; List<string> ips = null;
            bool ok = false; string ver = null, svc = null, uerr = null;
            if (okText == "") okText = T("Ενημερώθηκε στις ") + DateTime.Now.ToString("HH:mm:ss");
            bool done = await RunBusy(T("Ανανέωση…"), () =>
            {
                snap = Backend.GetSnapshot(); ips = Backend.HostIPs();
                ok = Backend.UsbipdPath() != null; u = new List<UsbDev>();
                if (ok)
                {
                    try { ver = Backend.UsbipdVersion(); svc = Backend.UsbipdService(); u = Backend.GetUsbDevices(); }
                    catch (Exception ex) { uerr = ex.Message; }
                }
            }, okText, false);
            if (!done) return;

            vms = snap.VMs; devs = u; hostIps = ips; usbipdOk = ok; usbipdVer = ver; usbipdSvc = svc; usbipdErr = uerr;
            logonTask = snap.LogonTask; bootTask = snap.BootTask;
            if (uerr != null) Log("usbipd: " + uerr);

            // κλειδιά δίσκων + υιοθέτηση ό,τι είναι ήδη σε VM (και από Hyper-V Manager)
            foreach (var d in snap.Disks) d.Key = Store.KeyOf(d.UniqueId, d.Serial, d.Size);
            var present = snap.Disks;
            cfg = Store.Update(c =>
            {
                bool changed = false;
                foreach (var d in present.Where(x => x.VM != null && !x.IsSystem))
                {
                    var a = c.Disks.FirstOrDefault(z => z.Key == d.Key);
                    if (a == null)
                    {
                        c.Disks.Add(new Assignment { Key = d.Key, UniqueId = d.UniqueId, Serial = d.Serial, Size = d.Size, Name = d.Name, VM = d.VM, LastNumber = d.Number, Since = DateTime.Now.ToString("s") });
                        changed = true;
                    }
                    else if (a.VM != d.VM || a.LastNumber != d.Number || a.Name != d.Name)
                    {
                        a.VM = d.VM; a.LastNumber = d.Number; a.Name = d.Name; changed = true;
                    }
                }
                return changed;
            });
            foreach (var d in present) { var a = cfg.Disks.FirstOrDefault(z => z.Key == d.Key); d.Saved = a != null ? a.VM : null; }
            var missing = cfg.Disks.Where(a => !present.Any(d => d.Key == a.Key))
                .Select(a => new DiskInfo { Key = a.Key, Name = a.Name, Serial = a.Serial, UniqueId = a.UniqueId, Size = a.Size, Saved = a.VM, Missing = true });
            disks = present.Concat(missing).ToList();

            var nowKeys = new HashSet<string>(present.Select(d => d.Key));
            newlyPresent = firstRefresh ? new List<string>() : nowKeys.Where(k => !lastPresent.Contains(k)).ToList();
            lastPresent = nowKeys;

            suppress = true;
            FillCombo(dVm); bool vmChanged = FillCombo(uVm);
            string h = uHost.Text;
            uHost.Items.Clear(); foreach (var ip in hostIps) uHost.Items.Add(ip);
            uHost.Text = h;
            suppress = false;
            if (vmChanged || uVmIp.Text.Length == 0) ApplyVmIp();

            FillDiskGrid();
            FillUsbGrid();
            UpdateSettingsView();

            if (!usbipdOk) { sideUsbipd.Text = T("●  usbipd: δεν υπάρχει"); sideUsbipd.ForeColor = Color.FromArgb(248, 113, 113); }
            else if (usbipdErr != null) { sideUsbipd.Text = T("●  usbipd: σφάλμα"); sideUsbipd.ForeColor = Color.FromArgb(251, 191, 36); }
            else
            {
                bool run = usbipdSvc == "Running";
                sideUsbipd.Text = "●  usbipd " + usbipdVer + " · " + (run ? T("τρέχει") : usbipdSvc);
                sideUsbipd.ForeColor = run ? Color.FromArgb(74, 222, 128) : Color.FromArgb(251, 191, 36);
            }
        }

        // Ξαναβάζει δίσκους στο VM τους: όσους μόλις ξαναμπήκαν (force) και, στην εκκίνηση του προγράμματος, όσους εκκρεμούν.
        async Task AutoReattach()
        {
            bool first = firstRefresh; firstRefresh = false;
            if (!cfg.AutoReattach || cfg.Disks.Count == 0) return;
            var savedPresent = disks.Where(d => !d.Missing && d.Saved != null && !d.IsSystem).ToList();
            var force = savedPresent.Where(d => newlyPresent.Contains(d.Key)).Select(d => d.Key).ToList();
            var pending = savedPresent.Where(d => d.VM == null).Select(d => d.Key).ToList();
            if (force.Count == 0 && !(first && pending.Count > 0)) return;

            string summary = null; List<RestoreItem> items = null;
            bool ok = await RunBusy(T("Αυτόματη επανασύνδεση…"), () => { summary = Restorer.Run(false, force, out items); }, null);
            if (!ok) return;
            LogItems(items);
            var attached = items.Where(x => x.Result == "attached").ToList();
            if (attached.Count > 0)
            {
                string msg = string.Join("\n", attached.Select(x =>
                {
                    var a = cfg.Disks.FirstOrDefault(z => z.Key == x.Key);
                    return a != null ? a.Name + " → " + a.VM : x.Msg;
                }));
                SetStatus(T("Αυτόματη επανασύνδεση: ") + attached.Count + T(" δίσκοι"), "ok");
                if (!Visible) tray.ShowBalloonTip(4000, T("Επανασύνδεση USB δίσκων"), msg, ToolTipIcon.Info);
            }
            await RefreshAll(null);
        }

        void LogItems(List<RestoreItem> items)
        {
            if (items == null) return;
            foreach (var it in items.Where(x => x.Result != "ok"))
            {
                var a = cfg.Disks.FirstOrDefault(z => z.Key == it.Key);
                Log("[" + it.Result + "] " + (a != null ? a.Name + " → " + a.VM + ": " : "") + it.Msg);
            }
        }

        bool FillCombo(ComboBox cb)
        {
            var prev = cb.SelectedItem as VmInfo; string name = prev != null ? prev.Name : null;
            cb.Items.Clear();
            foreach (var v in vms) cb.Items.Add(v);
            int idx = vms.FindIndex(x => x.Name == name);
            if (idx < 0) idx = vms.FindIndex(x => x.State == "Running");
            if (idx < 0 && vms.Count > 0) idx = 0;
            cb.SelectedIndex = idx;
            var now = cb.SelectedItem as VmInfo;
            return (now != null ? now.Name : null) != name;
        }

        async Task<bool> RunBusy(string msg, Action work, string okText, bool log = true)
        {
            if (busy) return false;
            busy = true;
            string prev = status.Text; Color prevC = status.ForeColor;
            SetStatus(msg, "busy");
            foreach (var c in busyLock) c.Enabled = false;
            UseWaitCursor = true;
            try
            {
                await Task.Run(work);
                if (okText != null) { SetStatus(okText, "ok"); if (log) Log(okText); }
                else { status.Text = prev; status.ForeColor = prevC; }
                return true;
            }
            catch (Exception ex)
            {
                string m = ex.Message;
                Log(T("ΣΦΑΛΜΑ: ") + m);
                SetStatus(T("Σφάλμα: ") + m.Split('\n')[0], "danger");
                if (Visible) MessageBox.Show(this, m, "HV USB Manager", MessageBoxButtons.OK, MessageBoxIcon.Error);
                else tray.ShowBalloonTip(5000, T("HV USB Manager — σφάλμα"), m.Split('\n')[0], ToolTipIcon.Error);
                return false;
            }
            finally
            {
                foreach (var c in busyLock) c.Enabled = true;
                UseWaitCursor = false;
                busy = false;
            }
        }

        // ------------------------------------------------ misc
        void ShowPage(Panel p, Button b)
        {
            foreach (var pg in pages) pg.Visible = pg == p;
            foreach (var n in navs)
            {
                bool a = n == b;
                n.Tag = a; n.BackColor = a ? Theme.SidebarHover : Theme.Sidebar;
                n.ForeColor = a ? Color.White : Theme.SidebarText;
                n.Font = a ? Theme.NavBold : Theme.Nav;
                n.Invalidate();
            }
        }

        void SetStatus(string text, string kind)
        {
            status.Text = (kind == "busy" ? "⏳  " : kind == "ok" ? "✓  " : kind == "danger" ? "✕  " : "") + text;
            status.ForeColor = kind == "busy" ? Theme.Accent : kind == "ok" ? Theme.Ok : kind == "danger" ? Theme.Danger : Theme.Muted;
        }

        void Log(string text)
        {
            if (logBox == null) return;
            foreach (var line in text.Replace("\r", "").Split('\n'))
                logBox.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "]  " + line + Environment.NewLine);
        }

        bool Ask(string text, bool warn = false)
        {
            if (!Visible) ShowFromTray();
            return MessageBox.Show(this, text, "HV USB Manager", MessageBoxButtons.YesNo,
                warn ? MessageBoxIcon.Warning : MessageBoxIcon.Question) == DialogResult.Yes;
        }

        void Info(string text) { MessageBox.Show(this, text, "HV USB Manager", MessageBoxButtons.OK, MessageBoxIcon.Information); }
    }

    // ============================================================ Entry
    static class Program
    {
        static bool IsAdmin()
        {
            try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }

        static volatile MainForm Current;

        static bool Has(string[] args, string a) { return args.Any(x => x.Equals(a, StringComparison.OrdinalIgnoreCase)); }

        [STAThread]
        static int Main(string[] args)
        {
            Backend.Demo = Has(args, "--demo");
            if (Backend.Demo) Store.Dir = Path.Combine(Path.GetTempPath(), "HVUsbManager-demo");
            Lang.Init(Store.Load().Language);
            foreach (var a in args) if (a.StartsWith("--lang=")) Lang.Init(a.Substring(7));

            // ---- Headless επαναφορά (scheduled task στην εκκίνηση, ως SYSTEM)
            if (Has(args, "--restore"))
            {
                if (!Backend.Demo && !IsAdmin()) { Store.FileLog(T("ΣΦΑΛΜΑ: --restore χωρίς δικαιώματα Administrator")); return 1; }
                try { List<RestoreItem> items; Restorer.Run(true, null, out items); return 0; }
                catch (Exception ex) { Store.FileLog(T("ΣΦΑΛΜΑ: ") + ex.Message); return 1; }
            }

            if (!Backend.Demo && !IsAdmin())
            {
                try
                {
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath)
                    { Verb = "runas", UseShellExecute = true, Arguments = string.Join(" ", args) });
                }
                catch { MessageBox.Show(T("Το HV USB Manager χρειάζεται δικαιώματα Administrator."), "HV USB Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                return 0;
            }

            // ---- Μία εκτέλεση UI: αν τρέχει ήδη (π.χ. στο tray), το φέρνουμε μπροστά
            bool created;
            using (var mutex = new Mutex(true, @"Local\HVUsbManager.UI", out created))
            {
                if (!created)
                {
                    try { EventWaitHandle.OpenExisting(@"Local\HVUsbManager.Show").Set(); } catch { }
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HVUsbManager.Show");
                var th = new Thread(() =>
                {
                    while (true)
                    {
                        showEvent.WaitOne();
                        var f = Current;
                        try { if (f != null) f.BeginInvoke((Action)f.ShowFromTray); } catch { }
                    }
                }) { IsBackground = true };
                th.Start();

                // Αλλαγή γλώσσας: το παράθυρο ξαναχτίζεται στην ίδια διεργασία
                bool hidden = Has(args, "--tray"); int page = -1;
                MainForm form;
                do
                {
                    form = new MainForm(hidden, page);
                    Current = form;
                    Application.Run(form);
                    if (form.Rebuild) { Lang.Init(Store.Load().Language); hidden = false; page = 2; }
                } while (form.Rebuild);
                Current = null;
                GC.KeepAlive(mutex);
            }
            return 0;
        }
    }
}
