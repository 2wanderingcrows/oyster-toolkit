param([string]$Browser)
# Throwaway: does a browser lose a launch made right after its last window closes? No Sound Mixer code involved.
Add-Type @'
using System; using System.Text; using System.Diagnostics; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Threading;
public static class P {
  delegate bool E(IntPtr h, IntPtr p);
  [DllImport("user32.dll")] static extern bool EnumWindows(E e, IntPtr p);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  static List<IntPtr> Wins(params int[] pids) { var r = new List<IntPtr>(); EnumWindows(delegate(IntPtr h, IntPtr p) { uint id; GetWindowThreadProcessId(h, out id); if (Array.IndexOf(pids, (int)id) >= 0 && IsWindowVisible(h)) { var s = new StringBuilder(64); GetClassName(h, s, 64); if (s.ToString() == "Chrome_WidgetWin_1") r.Add(h); } return true; }, IntPtr.Zero); return r; }
  static bool Wait(int n, int ms, params int[] pids) { var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) { if (Wins(pids).Count == n) return true; Thread.Sleep(10); } return false; }
  static Process Go(string exe, string args) { return Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false }); }
  public static string Trial(string exe, string args, int mode) {
    var a = Go(exe, args); if (!Wait(1, 20000, a.Id)) { try { a.Kill(); } catch { } return "SETUP no first window"; }
    Thread.Sleep(1500);
    foreach (var h in Wins(a.Id)) PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
    if (!Wait(0, 10000, a.Id)) return "SETUP didn't close";
    var t = Stopwatch.StartNew();
    if (mode < 0) a.WaitForExit(15000); else if (mode > 0) Thread.Sleep(mode);
    bool old = !a.HasExited; long at = t.ElapsedMilliseconds;
    var b = Go(exe, args);
    bool ok = Wait(1, 10000, a.Id, b.Id);
    string r = (ok ? "WINDOW" : "LOST") + " reopened after " + at + " ms, old process " + (old ? "still running" : "gone") + ", exits now: old " + (a.HasExited ? "gone" : "running") + ", new " + (b.HasExited ? "gone code " + b.ExitCode : "running");
    Process c = null;
    if (!ok) { c = Go(exe, args); r += "; second try: " + (Wait(1, 10000, a.Id, b.Id, c.Id) ? "WINDOW" : "LOST"); }
    foreach (var p in new[] { c, b, a }) if (p != null) try { foreach (var h in Wins(p.Id)) PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); if (!p.WaitForExit(8000)) p.Kill(); } catch { }
    Thread.Sleep(500);
    return r;
  }
}
'@
$exe = if ($Browser -eq 'edge') { "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" } else { "$env:ProgramFiles\Google\Chrome\Application\chrome.exe" }
$dir = Join-Path $env:RUNNER_TEMP "probe-$Browser"; New-Item -ItemType Directory $dir | Out-Null
$page = Join-Path $dir 'page.html'; Set-Content $page '<!doctype html><title>Probe</title><p>probe'
$args2 = "--user-data-dir=`"$dir\p`" --app=`"$(([Uri]$page).AbsoluteUri)`" --no-first-run --no-default-browser-check"
[void][P]::Trial($exe, $args2, -1)
foreach ($mode in 0, 50, 200, -1) {
  $lost = 0
  1..12 | ForEach-Object { $r = [P]::Trial($exe, $args2, $mode); if ($r -like 'LOST*') { $lost++ }; Write-Host "RESULT $Browser mode=$mode $r" }
  Write-Host "SUMMARY $Browser mode=$mode lost=$lost of 12"
}
