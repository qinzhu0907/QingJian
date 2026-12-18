using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Effects;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace QingJian
{
    public partial class App
    {
        Hotkeys keys;
        Options options = new Options();
        Forms.NotifyIcon tray;
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int data, int length);
        [DllImport("dwmapi.dll")]
        static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins data);
        [StructLayout(LayoutKind.Sequential)]
        struct Margins
        {
            public int Left, Right, Top, Bottom;
        }

        void Glass()
        {
            bool ok = false;
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(handle, 20, ref dark, 4);
                int val = options.Glass && !SystemParameters.HighContrast && (RenderCapability.Tier >> 16) > 0 ? 3 : 1;
                int ret = DwmSetWindowAttribute(handle, 38, ref val, 4);
                var m = new Margins
                {
                    Left = val == 3 ? -1 : 0
                };
                ok = ret == 0 && DwmExtendFrameIntoClientArea(handle, ref m) == 0 && val == 3;
                HwndSource.FromHwnd(handle).CompositionTarget.BackgroundColor = ok ? Colors.Transparent : Color.FromRgb(8, 17, 30);
            }
            catch
            {
            }

            win.Background = ok ? Brushes.Transparent : Ink("#08111E");
            UI<Grid>("Backdrop").Opacity = ok ? .84 : 1;
            UI<Grid>("Backdrop").Effect = ok ? new BlurEffect
            {
                Radius = 2
            }

            : null;
            UI<Grid>("Overlay").Children.OfType<Border>().First().Effect = ok ? new DropShadowEffect
            {
                BlurRadius = 25,
                Opacity = .3,
                ShadowDepth = 6
            }

            : null;
        }

        void Store()
        {
            int n;
            if (int.TryParse(UI<TextBox>("Delay").Text, out n) && n >= 1 && n <= 3600)
                options.IntervalSeconds = n;
            options.ManualReview = Checked("Review");
            if (!options.Save())
                Note("配置未能保存，当前设置仍可用。");
        }

        void ApplyKeys()
        {
            keys.Apply(options.Bindings);
            L("KeyNote").Text = keys.Errors != 0 ? "热键冲突 " + keys.Errors + " · 已降级" : keys.Active.Count(i => i != null) + " / 5 生效";
            L("KeyNote").Foreground = Ink(keys.Errors > 0 ? "#FFC582" : "#84D3C5");
            L("KeyNote").ToolTip = string.Join("\n", keys.Status);
            for (int i = 0; i < 5; i++)
                B(new[] { "Go", "Pause", "Continue", "Stop", "Abort" }[i]).ToolTip = keys.Status[i];
        }

        void Desktop()
        {
            handle = new WindowInteropHelper(win).Handle;
            HwndSource.FromHwnd(handle).AddHook(Hot);
            Glass();
            keys = new Hotkeys(handle);
            ApplyKeys();
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开轻简", null, (s, e) => ShowApp());
            menu.Items.Add(new Forms.ToolStripSeparator());
            for (int i = 0; i < 5; i++)
            {
                int j = i;
                menu.Items.Add(Hotkeys.Commands[j], null, (s, e) => Command(j));
            }

            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => win.Close());
            tray = new Forms.NotifyIcon
            {
                Text = "轻简 · QQ 群发助手",
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location),
                ContextMenuStrip = menu,
                Visible = true
            };
            tray.DoubleClick += delegate
            {
                ShowApp();
            };
        }

        void ShowApp()
        {
            win.Show();
            if (win.WindowState == WindowState.Minimized)
                win.WindowState = WindowState.Normal;
            win.Activate();
        }

        IntPtr Hot(IntPtr h, int msg, IntPtr key, IntPtr value, ref bool handled)
        {
            // Other window messages can carry a pointer-sized WPARAM, including during startup.
            const int WM_HOTKEY = 0x0312;
            if (msg != WM_HOTKEY)
                return IntPtr.Zero;
            long id = key.ToInt64();
            if (id < Hotkeys.First || id >= Hotkeys.First + Hotkeys.Commands.Length)
                return IntPtr.Zero;
            int i = (int)(id - Hotkeys.First);
            handled = true;
            Later(() => Command(i));
            return IntPtr.Zero;
        }

        void Command(int i)
        {
            if (i == 0)
            {
                if (!busy && !Showing)
                {
                    ShowApp();
                    Start(false);
                }

                return;
            }

            var b = current;
            if (b == null)
                return;
            switch (i)
            {
                case 1:
                    b.Paused = true;
                    Note("已暂停    点击继续可恢复，停止会取消剩余目标");
                    break;
                case 2:
                    b.Resume();
                    Note("继续执行任务…");
                    break;
                case 3:
                    b.Stop = true;
                    b.Paused = false;
                    Note("正在停止，采集时将尽量恢复分组…");
                    break;
                case 4:
                    b.Abort();
                    Note("已请求紧急中止，停止后请核对当前草稿");
                    break;
            }
        }

        static Brush Ink(string hex)
        {
            return (Brush)new BrushConverter().ConvertFromString(hex);
        }

        StackPanel Sheet
        {
            get
            {
                return UI<StackPanel>("Sheet");
            }
        }

        bool Showing
        {
            get
            {
                return UI<Grid>("Overlay").IsVisible;
            }
        }

        void CloseSheet()
        {
            UI<Grid>("Overlay").Visibility = Visibility.Collapsed;
            UI<Grid>("Console").IsEnabled = true;
            Sheet.Children.Clear();
            UI<StackPanel>("Actions").Children.Clear();
        }

        void OpenSheet(string title)
        {
            CloseSheet();
            L("Title").Text = title;
            UI<Grid>("Overlay").Visibility = Visibility.Visible;
            UI<Grid>("Console").IsEnabled = false;
            var scroll = Sheet.Parent as ScrollViewer;
            if (scroll != null)
                scroll.ScrollToTop();
        }

        TextBlock Text(string s, bool bold = false)
        {
            var x = new TextBlock
            {
                Text = s,
                Foreground = Ink(bold ? "#7FF0E0" : "#CFDFED"),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 23,
                FontSize = bold ? 15 : 13,
                Margin = new Thickness(0, 0, 10, 10)
            };
            Sheet.Children.Add(x);
            return x;
        }

        void ActionBtn(string s, Action a, bool primary = false)
        {
            var b = new Button
            {
                Content = s,
                Margin = new Thickness(9, 0, 0, 0),
                Padding = new Thickness(16, 8, 16, 8)
            };
            if (primary)
                b.Style = (Style)win.FindResource("Primary");
            b.Click += delegate
            {
                a();
            };
            UI<StackPanel>("Actions").Children.Add(b);
        }

        void KeyCenter()
        {
            OpenSheet("热键中心");
            Text("输入组合键或单个键名，例如 Ctrl+Alt+S、Ctrl+Shift+P、Alt+F12。留空即可解绑。冲突时优先使用备用键，所有按钮始终可用。");
            var boxes = new TextBox[5];
            for (int i = 0; i < 5; i++)
            {
                var line = new DockPanel
                {
                    Margin = new Thickness(0, 4, 0, 6)
                };
                line.Children.Add(new TextBlock { Text = Hotkeys.Commands[i], Width = 85, VerticalAlignment = VerticalAlignment.Center });
                boxes[i] = new TextBox
                {
                    Text = options.Bindings[i] ?? "",
                    Width = 172,
                    FontFamily = new FontFamily("Consolas")
                };
                line.Children.Add(boxes[i]);
                line.Children.Add(new TextBlock { Text = keys.Status[i], Foreground = Ink(keys.Status[i].StartsWith("冲突") ? "#FEC187" : "#87E4DB"), Margin = new Thickness(14, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                Sheet.Children.Add(line);
            }

            var glass = new CheckBox
            {
                Content = "启用系统亚克力效果（不支持时自动降级）",
                IsChecked = options.Glass,
                Margin = new Thickness(0, 15, 0, 10)
            };
            Sheet.Children.Add(glass);
            Text("开始键会先打开预览。暂停后点继续可恢复。逐群确认时，发送后点继续进入下一群。紧急中止会放弃剩余操作，已提交的消息无法撤回。");
            ActionBtn("恢复默认", () =>
            {
                options.Bindings = Hotkeys.Defaults.ToArray();
                ApplyKeys();
                Store();
                KeyCenter();
            });
            ActionBtn("保存并检测", () =>
            {
                options.Bindings = boxes.Select(x => x.Text.Trim()).ToArray();
                options.Glass = glass.IsChecked == true;
                Glass();
                ApplyKeys();
                Store();
                KeyCenter();
            }, true);
        }

        string Redacted()
        {
            return "QingJian 2.0.3   " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\r\n" + data.Stats.Report(data.Rows) + "\r\n" + string.Join("\r\n", data.Rows.Select((x, i) => "G" + (i + 1).ToString("D4") + "  " + x.State + "  " + (x.Id != "" ? "ID" : "PATH") + "  " + (x.Duplicate ? "DUP " : "") + (x.Hidden ? "HIDDEN " : "") + (x.Live ? "LIVE" : "UNRESOLVED") + "  " + x.Detail)) + "\r\n热键冲突数 " + (keys == null ? 0 : keys.Errors);
        }

        void Diagnostics()
        {
            OpenSheet("诊断与日志");
            Text("采集校验", true);
            Text(data.Stats.Report(data.Rows));
            Text("隐藏含采集前折叠的群，分组标称数可能含跨分组重复项。原始条数包含滚动重叠。成功表示按钮已提交并清空输入框，或已手动确认，送达以 QQ 为准。");
            Text("本次运行记录", true);
            Text(history.Count == 0 ? "没有任务记录" : string.Join("\n", history.AsEnumerable().Reverse().Take(300)));
            ActionBtn("导出脱敏日志", () =>
            {
                var s = new SaveFileDialog
                {
                    FileName = "轻简诊断-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt",
                    Filter = "文本|*.txt"
                };
                if (s.ShowDialog(win) == true)
                    try
                    {
                        File.WriteAllText(s.FileName, Redacted(), Encoding.UTF8);
                        Text("已导出。日志不含群名、群号、分组名称、聊天正文或文件路径。");
                    }
                    catch
                    {
                        Text("无法写入，请选择其他文件夹。");
                    }
            }, true);
        }

        void Help()
        {
            OpenSheet("使用说明");
            Text("01    准备与采集", true);
            Text("打开电脑版 QQ 的「联系人 → 群聊」，点击全量采集。程序会依次展开分组、滚动并读取群资料，完成后恢复分组。请保持 QQ 可见，采集时不要操作 QQ。账号切换后请清空目录重新读取。");
            Text("02    补充与校验", true);
            Text("可在选中群资料或显示带明确群号的搜索结果时补采当前页。导入 UTF-8 CSV 或 JSON 数组支持 group_id / uin、name、section、hidden、uid。导入条目与本地路径核对后才可发送。请查看诊断与日志了解缺口。");
            Text("03    试跑与发送", true);
            Text("首次请先选一个群试跑。试跑只打开群并检查输入框，可能标为已读。正式任务会占用鼠标和系统剪贴板，先粘贴文字，再添加静态图。逐群确认时请在 QQ 手动发送，清空后点击继续。未确认的图文也会转到手动确认。");
            Text("04    控制和中止", true);
            Text("可用托盘或热键控制。保留自动发送时，请保持桌面解锁并让 QQ 处于前台，不要切换会话。失败群不会自动重试，已提交的消息不能通过停止撤回。请仅向允许接收通知的群发送。");
            ActionBtn("清空群聊目录", () =>
            {
                data = new Catalog();
                client = null;
                history.Clear();
                query.Clear();
                Refresh();
                CloseSheet();
                Note("群聊目录已清空。");
            });
        }
    }
}
