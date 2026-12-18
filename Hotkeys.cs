using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Windows.Input;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace QingJian
{
    public class Options
    {
        public string[] Bindings = Hotkeys.Defaults.ToArray();
        public int IntervalSeconds = 5;
        public bool ManualReview = true, Glass = true;
        public static string FileName
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QingJian", "settings-v2.json");
            }
        }

        public static Options Load()
        {
            try
            {
                var o = new JavaScriptSerializer().Deserialize<Options>(File.ReadAllText(FileName));
                if (o.Bindings.Length == 5 && o.IntervalSeconds >= 1 && o.IntervalSeconds <= 3600)
                    return o;
            }
            catch
            {
            }

            return new Options();
        }

        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FileName));
                string tmp = FileName + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this), Encoding.UTF8);
                if (File.Exists(FileName))
                    File.Replace(tmp, FileName, null);
                else
                    File.Move(tmp, FileName);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public sealed class Hotkeys : IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterHotKey(IntPtr handle, int id, uint mods, uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr handle, int id);
        public static readonly string[] Commands =
        {
            "开始发送",
            "暂停",
            "继续",
            "停止",
            "紧急中止"
        };
        public static readonly string[] Defaults =
        {
            "Ctrl+Alt+S",
            "Ctrl+Alt+P",
            "Ctrl+Alt+R",
            "Ctrl+Alt+F11",
            "Ctrl+Alt+F12"
        };
        public readonly string[] Active = new string[5], Status = new string[5];
        readonly IntPtr handle;
        public int Errors;
        public const int First = 1500;
        public Hotkeys(IntPtr h)
        {
            handle = h;
        }

        public static bool Parse(string str, out uint mods, out uint vk)
        {
            mods = 0;
            vk = 0;
            var parts = (str ?? "").Split('+').Select(s => s.Trim()).ToArray();
            foreach (string p in parts.Take(parts.Length - 1))
            {
                switch (p.ToUpperInvariant())
                {
                    case "CTRL":
                    case "CONTROL":
                        mods |= 2;
                        break;
                    case "ALT":
                        mods |= 1;
                        break;
                    case "SHIFT":
                        mods |= 4;
                        break;
                    case "WIN":
                        mods |= 8;
                        break;
                    default:
                        return false;
                }
            }

            string key = parts.Last();
            Key code;
            if (key.Length == 1 && char.IsDigit(key[0]))
                key = "D" + key;
            if (!RegexKey(key) || !Enum.TryParse<Key>(key, true, out code) || !Enum.IsDefined(typeof(Key), code))
                return false;
            vk = (uint)KeyInterop.VirtualKeyFromKey(code);
            return vk > 0 && vk < 255 && !(vk >= 160 && vk <= 165) && vk != 91 && vk != 92 && vk != 16 && vk != 17 && vk != 18;
        }

        static bool RegexKey(string s)
        {
            return System.Text.RegularExpressions.Regex.IsMatch(s, @"^[a-zA-Z][a-zA-Z0-9]*$");
        }

        bool Bind(int i, string str, HashSet<string> taken, out string reason)
        {
            uint mods, key;
            reason = "";
            if (!Parse(str, out mods, out key))
            {
                reason = "无效键位";
                return false;
            }

            var code = mods + "/" + key;
            if (taken.Contains(code))
            {
                reason = "与本软件其他操作重复";
                return false;
            }

            if (!RegisterHotKey(handle, First + i, mods | 0x4000, key))
            {
                int err = Marshal.GetLastWin32Error();
                reason = err == 1409 ? "被系统或其他应用占用" : "系统拒绝注册 (" + err + ")";
                return false;
            }

            taken.Add(code);
            Active[i] = str;
            return true;
        }

        public void Apply(string[] settings)
        {
            Dispose();
            var used = new HashSet<string>();
            Errors = 0;
            for (int i = 0; i < 5; i++)
            {
                string s = (settings[i] ?? "").Trim();
                string reason;
                if (s == "")
                {
                    Status[i] = "未绑定 · 按钮可用";
                    continue;
                }

                if (Bind(i, s, used, out reason))
                    Status[i] = "已生效  " + s;
                else
                {
                    Errors++;
                    Status[i] = "冲突  " + s + " · " + reason;
                }
            }

            for (int i = 0; i < 5; i++)
                if (Status[i].StartsWith("冲突"))
                {
                    string msg;
                    foreach (var alt in new[]
                    {
                        Defaults[i],
                        "Ctrl+Shift+Alt+F" + (i + 7)
                    }

                    )
                        if (Bind(i, alt, used, out msg))
                            break;
                    Status[i] += Active[i] == null ? " · 仅按钮" : " · 改用 " + Active[i];
                }
        }

        public void Dispose()
        {
            for (int i = 0; i < 5; i++)
            {
                if (Active[i] != null)
                    UnregisterHotKey(handle, First + i);
                Active[i] = null;
            }
        }
    }
}
