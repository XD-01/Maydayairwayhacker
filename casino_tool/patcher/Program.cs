using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace MaydayCasino
{
    internal static class Program
    {
        internal const string SteamAppId = "5460910";
        internal const string Marker = "MaydayCasinoHook";
        internal static bool NoCatch;

        [STAThread]
        private static void Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbedded;

            if (args.Length > 0 && args[0] == "-restore")
            {
                string g = GameDir();
                if (g != null) Restore(g);
                return;
            }

            if (args.Length > 0 && args[0] == "-selftest")
            {
                SelfTest(args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "maydaycasino_selftest.log"));
                return;
            }

            if (args.Length > 0 && args[0] == "-probe")
            {
                string gd = GameDir();
                if (gd != null && !GameRunning())
                {
                    Restore(gd);
                    NoCatch = true;
                    Install(gd);
                }
                return;
            }

            if (args.Length > 0 && args[0] == "-install")
            {
                string gd = GameDir();
                if (gd != null && !GameRunning() && !ContainsMarker(AsmPath(gd))) Install(gd);
                return;
            }

            if (args.Length > 0 && args[0] == "-launch")
            {
                string gd = GameDir();
                if (gd != null) Launch(gd);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ToolForm());
        }

        private static System.Reflection.Assembly ResolveEmbedded(object sender, ResolveEventArgs e)
        {
            if (!e.Name.StartsWith("Mono.Cecil", StringComparison.Ordinal)) return null;
            using (Stream s = typeof(Program).Assembly.GetManifestResourceStream("Mono.Cecil.dll"))
            {
                if (s == null) return null;
                byte[] buf = new byte[s.Length];
                int off = 0;
                while (off < buf.Length)
                {
                    int n = s.Read(buf, off, buf.Length - off);
                    if (n <= 0) break;
                    off += n;
                }
                return System.Reflection.Assembly.Load(buf);
            }
        }

        internal static string GameDir()
        {
            string d = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            if (File.Exists(Path.Combine(d, "MaydayAirways.exe"))) return d;
            string p = d;
            for (int i = 0; i < 6 && !string.IsNullOrEmpty(p); i++)
            {
                p = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, "MaydayAirways.exe"))) return p;
            }
            return null;
        }

        internal static string AsmPath(string dir) => Path.Combine(dir, @"MaydayAirways_Data\Managed\Assembly-CSharp.dll");
        internal static string OrigPath(string dir) => AsmPath(dir) + ".orig";
        internal static string PayloadPath(string dir) => Path.Combine(dir, @"CasinoOverlay\CasinoOverlayPayload.dll");

        internal static bool ContainsMarker(string file)
        {
            if (!File.Exists(file)) return false;
            return ContainsBytes(file, Encoding.ASCII.GetBytes(Marker));
        }

        internal static bool ContainsUtf16(string file, string text)
        {
            if (!File.Exists(file)) return false;
            return ContainsBytes(file, Encoding.Unicode.GetBytes(text));
        }

        private static bool ContainsBytes(string file, byte[] needle)
        {
            using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] buf = new byte[1 << 20];
                int carry = 0;
                int n;
                while ((n = fs.Read(buf, carry, buf.Length - carry)) > 0)
                {
                    int len = carry + n;
                    if (IndexOf(buf, len, needle) >= 0) return true;
                    carry = Math.Min(needle.Length - 1, len);
                    if (carry > 0) Array.Copy(buf, len - carry, buf, 0, carry);
                }
            }
            return false;
        }

        private static int IndexOf(byte[] hay, int len, byte[] needle)
        {
            int last = len - needle.Length;
            for (int i = 0; i <= last; i++)
            {
                int j = 0;
                while (j < needle.Length && hay[i + j] == needle[j]) j++;
                if (j == needle.Length) return i;
            }
            return -1;
        }

        internal static bool GameRunning() => Process.GetProcessesByName("MaydayAirways").Length > 0;
        internal static bool SteamRunning() => Process.GetProcessesByName("steam").Length > 0;

        internal static void ExtractPayload(string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using (Stream s = typeof(Program).Assembly.GetManifestResourceStream("CasinoOverlayPayload.dll"))
            {
                if (s == null) throw new Exception("缺少内置负载");
                using (FileStream fs = new FileStream(target, FileMode.Create, FileAccess.Write))
                {
                    s.CopyTo(fs);
                }
            }
        }

        internal static bool Restore(string dir)
        {
            string orig = OrigPath(dir);
            string asm = AsmPath(dir);
            if (!File.Exists(orig)) return false;
            if (GameRunning()) return false;
            File.Copy(orig, asm, true);
            return true;
        }

        internal static void Install(string dir)
        {
            string asm = AsmPath(dir);
            string orig = OrigPath(dir);
            string payload = PayloadPath(dir);

            if (!File.Exists(asm)) throw new Exception("找不到 Assembly-CSharp.dll");

            ExtractPayload(payload);

            // 未打补丁的原始文件才作为补丁源，保证重复运行不会叠加
            File.Copy(asm, orig, true);
            Patch(orig, asm, payload);
        }

        private static void Patch(string src, string dst, string payloadPath)
        {
            string tmp = dst + ".new";
            try
            {
                DefaultAssemblyResolver resolver = new DefaultAssemblyResolver();
                resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(src)));
                string gd = GameDir();
                if (gd != null) resolver.AddSearchDirectory(Path.GetDirectoryName(AsmPath(gd)));

                AssemblyDefinition asmDef = AssemblyDefinition.ReadAssembly(src, new ReaderParameters
                {
                    ReadingMode = ReadingMode.Immediate,
                    ReadSymbols = false,
                    InMemory = true,
                    AssemblyResolver = resolver
                });

                using (asmDef)
                {
                    ModuleDefinition mod = asmDef.MainModule;
                    TypeDefinition boot = mod.GetType("Mayday.CoreBoot");
                    if (boot == null) throw new Exception("CoreBoot 未找到");

                    if (boot.Methods.Any(m => m.Name == Marker)) throw new Exception("已注入");

                    MethodDefinition bootMethod = boot.Methods.FirstOrDefault(m => m.Name == "Boot");
                    if (bootMethod == null || bootMethod.Body == null) throw new Exception("CoreBoot.Boot 未找到");

                    IMetadataScope corlib = mod.TypeSystem.CoreLibrary;

                    var tAssembly = new TypeReference("System.Reflection", "Assembly", mod, corlib, false);
                    var tType = new TypeReference("System", "Type", mod, corlib, false);
                    var tMethodInfo = new TypeReference("System.Reflection", "MethodInfo", mod, corlib, false);
                    var tMethodBase = new TypeReference("System.Reflection", "MethodBase", mod, corlib, false);
                    var tException = new TypeReference("System", "Exception", mod, corlib, false);
                    var tObjectArray = new ArrayType(mod.TypeSystem.Object);

                    var mLoadFrom = new MethodReference("LoadFrom", tAssembly, tAssembly) { HasThis = false };
                    mLoadFrom.Parameters.Add(new ParameterDefinition(mod.TypeSystem.String));

                    var mGetType = new MethodReference("GetType", tType, tAssembly) { HasThis = true };
                    mGetType.Parameters.Add(new ParameterDefinition(mod.TypeSystem.String));

                    var mGetMethod = new MethodReference("GetMethod", tMethodInfo, tType) { HasThis = true };
                    mGetMethod.Parameters.Add(new ParameterDefinition(mod.TypeSystem.String));

                    var mInvoke = new MethodReference("Invoke", mod.TypeSystem.Object, tMethodBase) { HasThis = true };
                    mInvoke.Parameters.Add(new ParameterDefinition(mod.TypeSystem.Object));
                    mInvoke.Parameters.Add(new ParameterDefinition(tObjectArray));

                    var hook = new MethodDefinition(Marker,
                        MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig,
                        mod.TypeSystem.Void);
                    hook.Body.MaxStackSize = 3;
                    boot.Methods.Add(hook);

                    ILProcessor il = hook.Body.GetILProcessor();
                    Instruction ret = il.Create(OpCodes.Ret);
                    Instruction catchStart = il.Create(OpCodes.Pop);

                    il.Append(il.Create(OpCodes.Ldstr, payloadPath));
                    il.Append(il.Create(OpCodes.Call, mLoadFrom));
                    il.Append(il.Create(OpCodes.Ldstr, "CasinoOverlay.Loader"));
                    il.Append(il.Create(OpCodes.Callvirt, mGetType));
                    il.Append(il.Create(OpCodes.Ldstr, "Start"));
                    il.Append(il.Create(OpCodes.Callvirt, mGetMethod));
                    il.Append(il.Create(OpCodes.Ldnull));
                    il.Append(il.Create(OpCodes.Ldc_I4_0));
                    il.Append(il.Create(OpCodes.Newarr, mod.TypeSystem.Object));
                    il.Append(il.Create(OpCodes.Callvirt, mInvoke));
                    il.Append(il.Create(OpCodes.Pop));

                    if (NoCatch)
                    {
                        il.Append(ret);
                    }
                    else
                    {
                        il.Append(il.Create(OpCodes.Leave, ret));
                        il.Append(catchStart);
                        il.Append(il.Create(OpCodes.Leave, ret));
                        il.Append(ret);

                        hook.Body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Catch)
                        {
                            CatchType = tException,
                            TryStart = hook.Body.Instructions[0],
                            TryEnd = catchStart,
                            HandlerStart = catchStart,
                            HandlerEnd = ret
                        });
                    }

                    ILProcessor bil = bootMethod.Body.GetILProcessor();
                    bil.InsertBefore(bootMethod.Body.Instructions[0], bil.Create(OpCodes.Call, hook));

                    asmDef.Write(tmp);
                }

                File.Copy(tmp, dst, true);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        internal static void Launch(string dir)
        {
            if (SteamRunning())
            {
                Process.Start(new ProcessStartInfo("steam://rungameid/" + SteamAppId) { UseShellExecute = true });
                return;
            }
            Process.Start(new ProcessStartInfo(Path.Combine(dir, "MaydayAirways.exe")) { WorkingDirectory = dir, UseShellExecute = true });
        }

        private static void SelfTest(string logPath)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                string dir = GameDir();
                sb.AppendLine("game=" + dir);
                string asm = AsmPath(dir);
                string source = File.Exists(OrigPath(dir)) ? OrigPath(dir) : asm;
                string srcCopy = Path.Combine(Path.GetTempPath(), "mac_orig.dll");
                string outCopy = Path.Combine(Path.GetTempPath(), "mac_patched.dll");
                string payload = PayloadPath(dir);

                File.Copy(source, srcCopy, true);
                ExtractPayload(payload);
                Patch(srcCopy, outCopy, payload);

                using (AssemblyDefinition a = ReadAsm(asm))
                using (AssemblyDefinition b = ReadAsm(outCopy))
                {
                    sb.AppendLine("types orig=" + a.MainModule.Types.Count + " patched=" + b.MainModule.Types.Count);
                    sb.AppendLine("methods orig=" + CountMethods(a.MainModule) + " patched=" + CountMethods(b.MainModule));

                    TypeDefinition boot = b.MainModule.GetType("Mayday.CoreBoot");
                    MethodDefinition hook = boot.Methods.FirstOrDefault(m => m.Name == Marker);
                    sb.AppendLine("hook=" + (hook != null));
                    if (hook != null)
                    {
                        sb.AppendLine("hook il=" + hook.Body.Instructions.Count + " handlers=" + hook.Body.ExceptionHandlers.Count);
                    }
                    MethodDefinition bootM = boot.Methods.First(m => m.Name == "Boot");
                    sb.AppendLine("boot first=" + bootM.Body.Instructions[0]);
                    sb.AppendLine("boot second=" + bootM.Body.Instructions[1]);
                }

                sb.AppendLine("size orig=" + new FileInfo(asm).Length + " patched=" + new FileInfo(outCopy).Length);
                sb.AppendLine("result=OK");
            }
            catch (Exception e)
            {
                sb.AppendLine("result=FAIL " + e);
            }
            File.WriteAllText(logPath, sb.ToString());
        }

        private static AssemblyDefinition ReadAsm(string path)
        {
            DefaultAssemblyResolver resolver = new DefaultAssemblyResolver();
            string gd = GameDir();
            if (gd != null) resolver.AddSearchDirectory(Path.GetDirectoryName(AsmPath(gd)));
            return AssemblyDefinition.ReadAssembly(path, new ReaderParameters
            {
                ReadingMode = ReadingMode.Immediate,
                InMemory = true,
                AssemblyResolver = resolver
            });
        }

        private static int CountMethods(ModuleDefinition m)
        {
            int n = 0;
            foreach (TypeDefinition t in m.Types) n += CountMethods(t);
            return n;
        }

        private static int CountMethods(TypeDefinition t)
        {
            int n = t.Methods.Count;
            foreach (TypeDefinition c in t.NestedTypes) n += CountMethods(c);
            return n;
        }
    }

    internal sealed class ToolForm : Form
    {
        private readonly Label status;
        private readonly Button launch;
        private readonly Button restore;
        private readonly Button close;

        internal ToolForm()
        {
            Text = "MaydayCasino";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(392, 118);
            BackColor = Color.FromArgb(16, 16, 18);
            ForeColor = Color.FromArgb(240, 200, 60);
            Font = new Font("Microsoft YaHei UI", 9f);

            status = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(14, 14, 364, 44),
                Text = "准备中…",
                ForeColor = Color.FromArgb(235, 235, 235)
            };

            launch = NewButton("启动", 14, 74, 112);
            restore = NewButton("恢复", 140, 74, 112);
            close = NewButton("退出", 266, 74, 112);

            launch.Click += (s, e) =>
            {
                string d = Program.GameDir();
                if (d != null) Program.Launch(d);
                Close();
            };
            restore.Click += (s, e) =>
            {
                string d = Program.GameDir();
                if (d == null) { SetStatus("找不到游戏目录"); return; }
                if (Program.GameRunning()) { SetStatus("请先退出游戏"); return; }
                if (Program.Restore(d)) { SetStatus("已恢复原版"); launch.Enabled = false; }
                else SetStatus("没有可用的备份");
            };
            close.Click += (s, e) => Close();

            Controls.Add(status);
            Controls.Add(launch);
            Controls.Add(restore);
            Controls.Add(close);

            Shown += (s, e) => Run();
        }

        private Button NewButton(string text, int x, int y, int w)
        {
            var b = new Button
            {
                Text = text,
                Bounds = new Rectangle(x, y, w, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(38, 34, 26),
                ForeColor = Color.FromArgb(240, 200, 60)
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(120, 100, 40);
            return b;
        }

        private void SetStatus(string text)
        {
            status.Text = text;
        }

        private void Run()
        {
            launch.Enabled = false;

            string dir = Program.GameDir();
            if (dir == null)
            {
                SetStatus("请把本程序放到 Mayday Airways 游戏目录下运行");
                return;
            }

            try
            {
                string asm = Program.AsmPath(dir);
                bool patched = Program.ContainsMarker(asm);
                if (patched && !Program.ContainsUtf16(asm, Program.PayloadPath(dir)))
                {
                    if (Program.GameRunning())
                    {
                        SetStatus("游戏正在运行，请先完全退出再运行本程序");
                        return;
                    }
                    Program.Restore(dir);
                    patched = false;
                }

                if (!patched)
                {
                    if (Program.GameRunning())
                    {
                        SetStatus("游戏正在运行，请先完全退出再运行本程序");
                        return;
                    }
                    SetStatus("正在注入…");
                    Application.DoEvents();
                    Program.Install(dir);
                    SetStatus("注入完成，正在启动游戏");
                }
                else
                {
                    Program.ExtractPayload(Program.PayloadPath(dir));
                    SetStatus("已就绪，正在启动游戏");
                }

                launch.Enabled = true;

                if (!Program.GameRunning())
                {
                    Program.Launch(dir);
                    BeginInvoke(new Action(() => Close()));
                }
            }
            catch (Exception e)
            {
                SetStatus("失败: " + e.Message);
            }
        }
    }
}
