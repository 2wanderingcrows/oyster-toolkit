import sys
p=sys.argv[1]; s=open(p,encoding='utf-8-sig',newline='').read().replace('\r\n','\n')
o='''                Process.Start(new ProcessStartInfo(exe, "--user-data-dir='''
assert s.count(o)==1
s=s.replace(o,'                last = '+o.strip())
q='            Action openMain = delegate\n'
assert s.count(q)==1
s=s.replace(q,'            Process last = null;\n            Func<string> lastSays = delegate { try { return last == null ? "none" : last.Id + (last.HasExited ? " exited code " + last.ExitCode + " at " + last.ExitTime.ToString("mm:ss.fff") : " still running"); } catch (Exception ex) { return ex.Message; } };\n'+q)
a='''                openMain();
                if (!wait(1)) fails.Add("the original didn't open again");
'''
b='''                Func<string> diag = delegate {
                    var l = new List<string>();
                    foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                        try { string cl = Procs.CommandLine((uint)p.Id); if (cl.Length == 0) l.Add(p.Id + ":EMPTY COMMAND LINE"); if (cl.IndexOf(main, StringComparison.OrdinalIgnoreCase) >= 0) { int k = cl.IndexOf("--type="); l.Add(p.Id + ":" + (k < 0 ? "MAIN started " + p.StartTime.ToString("mm:ss.fff") : cl.Substring(k + 7, 8))); } } catch { }
                    var ws = new List<string>();
                    foreach (var w in BrowserWindows()) { uint pid; GetWindowThreadProcessId(w, out pid); ws.Add(w + "/pid " + pid + "/title '" + Tt(w) + "'/commandline " + Procs.CommandLine(pid).Length + "/id '" + Shortcut.WindowAumid(w) + "'/" + (Procs.CommandLine(pid).IndexOf(main, StringComparison.OrdinalIgnoreCase) >= 0 ? "main" : "other")); }
                    return DateTime.Now.ToString("mm:ss.fff") + " procs[" + string.Join(", ", l.ToArray()) + "] windows[" + string.Join(", ", ws.ToArray()) + "] first window exists " + IsWindow(first);
                };
                string d0 = diag();
                openMain();
                bool came = wait(1);
                string d1 = came ? "" : diag(); string d2 = came ? "" : lastSays();
                if (!came) { openMain(); bool second = wait(1); fails.Add("the original didn't open again | AT LAUNCH " + d0 + " | LAUNCHED PROCESS " + d2 + " | 15 S LATER " + d1 + " | launched once more: " + (second ? "opened" : "still nothing " + diag())); }
                else if (Environment.GetEnvironmentVariable("SHOW") == "1") Console.WriteLine("ok run, AT LAUNCH " + d0);
                if (!came) { }
'''
assert s.count(a)==1
k='        internal static string OriginalCheck(string exe)\n'
assert s.count(k)==1
s=s.replace(k,'''        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        static string Tt(IntPtr h) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256); return sb.ToString(); }
'''+k)
c='''                openMain(); wait(1); openMain();
                if (!wait(2)) fails.Add("two originals didn't open");
'''
assert s.count(c)==1
s=s.replace(c,'''                string e0 = diag(); openMain(); bool e1 = wait(1); string e2 = lastSays(), e3 = e1 ? "" : diag(); openMain();
                if (!wait(2)) fails.Add("two originals didn't open | AT LAUNCH " + e0 + " | FIRST CAME " + e1 + " | LAUNCHED PROCESS " + e2 + " | THEN " + e3 + " | AT END " + diag());
''')
open(p,'w',encoding='utf-8-sig',newline='').write(s.replace(a,b).replace('\n','\r\n'))
