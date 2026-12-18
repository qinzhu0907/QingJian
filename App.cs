using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using System.Windows.Input;
using System.Windows.Threading;

namespace QingJian
{
    public partial class App
    {
        Window win;
        Client client;
        Catalog data = new Catalog();
        List<BitmapSource> photos = new List<BitmapSource>();
        List<string> history = new List<string>();
        Bridge current;
        IntPtr handle;
        string last;
        TextBox body, query;
        ListBox list;
        CheckBox all;
        bool busy;
        int filter;
        readonly string[] filters =
        {
            "全部",
            "重名群",
            "隐藏群",
            "已选",
            "失败",
            "待核实"
        };
        T UI<T>(string name)
            where T : FrameworkElement
        {
            return (T)win.FindName(name);
        }

        Button B(string s)
        {
            return UI<Button>(s);
        }

        TextBlock L(string s)
        {
            return UI<TextBlock>(s);
        }

        bool Checked(string s)
        {
            return UI<CheckBox>(s).IsChecked == true;
        }

        void Later(Action action)
        {
            win.Dispatcher.BeginInvoke(action);
        }

        void Note(string s)
        {
            L("State").Text = s;
            L("State").ToolTip = s;
            if (tray != null)
                tray.Text = s.Length > 50 ? s.Substring(0, 50) : s;
        }

        void Tell(string s)
        {
            Note(s);
        }

        void Log(string s)
        {
            history.Add(DateTime.Now.ToString("HH:mm:ss") + "    " + s);
        }

        static bool Matches(Target t, int index)
        {
            return index == 0 || index == 1 && t.Duplicate || index == 2 && t.Hidden || index == 3 && t.Chosen || index == 4 && t.State == "失败" || index == 5 && t.State == "待核实";
        }

        void Refresh()
        {
            var s = query.Text.Trim();
            var items = data.Rows;
            var visible = items.Where(t => Matches(t, filter) && (t.Label + " " + t.Uid).IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            list.ItemsSource = visible;
            L("FindHint").Visibility = s == "" ? Visibility.Visible : Visibility.Collapsed;
            UI<StackPanel>("Empty").Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            L("EmptyTitle").Text = items.Count == 0 ? "从 QQ 读取群聊" : "没有匹配的群聊";
            L("EmptyHint").Text = items.Count == 0 ? "打开「联系人 › 群聊」，点击全量采集\n程序会展开各分组，完成后恢复" : "请尝试其他筛选条件";
            UpdateCount();
        }

        void UpdateCount()
        {
            int n = data.Rows.Count(x => x.Chosen);
            L("Count").Text = data.Rows.Count.ToString("D3");
            L("Summary").Text = "已选 " + n + " / " + data.Rows.Count;
            all.IsChecked = list.Items.Count > 0 && list.Items.Cast<Target>().All(x => x.Chosen);
            L("ListTip").Text = "显示 " + list.Items.Count + " 个群";
            int i = 0;
            foreach (Button b in UI<System.Windows.Controls.Primitives.UniformGrid>("Filters").Children)
            {
                b.Content = filters[i] + " " + data.Rows.Count(t => Matches(t, i));
                b.Foreground = Ink(filter == i ? "#7CEBDF" : "#B5C9DA");
                b.Background = Ink(filter == i ? "#265B69" : "#1B3045");
                i++;
            }
        }

        static Image Img(BitmapSource bmp, int width, int height)
        {
            return new Image
            {
                Source = bmp,
                MaxWidth = width,
                MaxHeight = height,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left
            };
        }

        void Counts()
        {
            L("Chars").Text = body.Text.Length + " 字 · " + photos.Count + " / 9 张";
            L("Placeholder").Visibility = body.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void RenderPics()
        {
            var strip = UI<WrapPanel>("Photos");
            strip.Children.Clear();
            UI<ScrollViewer>("Strip").Visibility = photos.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var p in photos)
            {
                var panel = new Grid
                {
                    Width = 56,
                    Height = 41,
                    Margin = new Thickness(0, 0, 8, 0),
                    Background = Ink("#263F55")
                };
                var img = Img(p, 56, 41);
                img.HorizontalAlignment = HorizontalAlignment.Center;
                panel.Children.Add(img);
                var rm = new Button
                {
                    Content = "×",
                    Padding = new Thickness(4, 0, 4, 1),
                    VerticalAlignment = VerticalAlignment.Top,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    ToolTip = "移除图片"
                };
                rm.Click += delegate
                {
                    photos.Remove(p);
                    RenderPics();
                };
                panel.Children.Add(rm);
                strip.Children.Add(panel);
            }

            Counts();
        }

        void AddPic(BitmapSource p)
        {
            if (photos.Count >= 9)
                throw new InvalidOperationException("一条消息最多放 9 张图片。");
            if (p == null || p.PixelWidth * (long)p.PixelHeight > 32000000L)
                throw new InvalidOperationException("图片无效或分辨率过大。");
            if (!p.IsFrozen)
                p.Freeze();
            photos.Add(p);
            RenderPics();
        }

        void Files(string[] paths)
        {
            foreach (string f in paths)
                try
                {
                    if (new FileInfo(f).Length > 32 * 1024 * 1024)
                        throw new InvalidOperationException("单张图片不能超过 32 MB。");
                    using (var s = File.OpenRead(f))
                    {
                        var bm = new BitmapImage();
                        bm.BeginInit();
                        bm.CacheOption = BitmapCacheOption.OnLoad;
                        bm.StreamSource = s;
                        bm.EndInit();
                        AddPic(bm);
                    }
                }
                catch (Exception ex)
                {
                    Tell("未添加 " + Path.GetFileName(f) + "\n" + ex.Message);
                    break;
                }
        }

        void AddImages()
        {
            var dlg = new OpenFileDialog
            {
                Title = "选择图片",
                Multiselect = true,
                Filter = "静态图片|*.png;*.jpg;*.jpeg;*.bmp"
            };
            if (dlg.ShowDialog(win) == true)
                Files(dlg.FileNames);
        }

        void Mode()
        {
            L("Mode").Text = Checked("Review") ? "在 QQ 核对并手动发送，清空输入框后点「继续」。" : "核验通过后自动发送。无法回读图文时转为逐群确认。";
        }

        void Busy(bool b)
        {
            busy = b;
            UI<Grid>("Setup").IsEnabled = !b;
            foreach (var n in new[]
            {
                "Go",
                "Test",
                "History",
                "Keys",
                "Help"
            }

            )
                B(n).IsEnabled = !b;
            foreach (var n in new[]
            {
                "Pause",
                "Continue",
                "Stop",
                "Abort"
            }

            )
                B(n).IsEnabled = b;
        }

        void Process(Action<Bridge> action)
        {
            if (busy)
                return;
            current = new Bridge();
            Busy(true);
            last = "";
            var b = current;
            b.Status = s => Later(() =>
            {
                if (!b.Paused)
                    Note(s);
            });
            UI<Border>("Progress").Width = 0;
            var thread = new Thread(new ThreadStart(delegate
            {
                try
                {
                    action(b);
                }
                catch (OperationCanceledException)
                {
                    last = b.Emergency ? "任务已紧急中止。请检查当前 QQ 界面和草稿。" : "任务已停止。请核实已处理的群。";
                }
                catch (Exception ex)
                {
                    last = "操作未完成  ·  " + ex.Message;
                }
                finally
                {
                    Later(delegate
                    {
                        current = null;
                        Busy(false);
                        Refresh();
                        Note(last);
                        Log(last);
                        if (win.WindowState != WindowState.Minimized)
                            win.Activate();
                    });
                }
            }));
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        void Read(bool more)
        {
            Note(more ? "正在读取当前页的群资料…" : "准备采集，请保持 QQ 群聊列表可见…");
            Process(delegate (Bridge b)
            {
                var c = b.Connect();
                var result = more ? b.Supplement() : b.Scan();
                b.Check();
                c.Root = null;
                Later(delegate
                {
                    if (more)
                    {
                        foreach (var x in result.Rows)
                            data.Merge(x);
                        data.Stats.Raw += result.Stats.Raw;
                        data.Stats.Issues.AddRange(result.Stats.Issues);
                        data.Mark();
                    }
                    else
                    {
                        if (client == null || client.Handle == c.Handle && client.Pid == c.Pid)
                            result.Integrate(data, true);
                        data = result;
                        client = c;
                    }

                    filter = 0;
                    query.Clear();
                    Refresh();
                    last = more ? "当前页补采 " + result.Rows.Count + " 个群，未关联项目请全量采集。" : "已核对 " + data.Stats.Located + " 个位置    当前目录 " + data.Rows.Count + " 个群    缺口 " + data.Stats.Missing + "    详见诊断与日志";
                });
            });
        }

        void Import()
        {
            var dlg = new OpenFileDialog
            {
                Filter = "群列表 (*.csv, *.json)|*.csv;*.json"
            };
            if (dlg.ShowDialog(win) != true)
                return;
            try
            {
                if (new FileInfo(dlg.FileName).Length > 8388608)
                    throw new FormatException();
                var add = Catalog.Parse(File.ReadAllText(dlg.FileName, new System.Text.UTF8Encoding(false, true)), Path.GetExtension(dlg.FileName).ToLowerInvariant() == ".json");
                int before = data.Rows.Count;
                foreach (var x in add.Rows)
                    data.Merge(x);
                data.Stats.Raw += add.Stats.Raw;
                data.Stats.Issues.AddRange(add.Stats.Issues);
                data.Mark();
                filter = 0;
                query.Clear();
                Refresh();
                Note("已处理 " + add.Stats.Raw + " 条，新增 " + (data.Rows.Count - before) + " 个群。未定位项请先全量采集。");
            }
            catch
            {
                Note("无法导入。请选择 UTF-8 CSV 或 JSON 数组，检查字段和格式。");
            }
        }

        void Start(bool dry)
        {
            if (busy || Showing)
                return;
            var chosen = data.Queue();
            if (chosen.Count == 0)
            {
                Tell("请先采集并勾选目标群。");
                return;
            }

            string message = String.IsNullOrWhiteSpace(body.Text) ? "" : body.Text;
            if (!dry && message.Length == 0 && photos.Count == 0)
            {
                Tell("请输入文字或添加图片。");
                return;
            }

            int delay;
            if (!int.TryParse(UI<TextBox>("Delay").Text, out delay) || delay < 1 || delay > 3600)
            {
                Tell("群间隔请填 1 到 3600 之间的整数。");
                return;
            }

            bool timed = Checked("Timed") && !dry, review = Checked("Review");
            DateTime when = DateTime.Now;
            if (timed && (!DateTime.TryParseExact(UI<TextBox>("When").Text.Trim(), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out when) || when <= DateTime.Now))
            {
                Tell("请设置未来的本机时间，格式为 yyyy-MM-dd HH:mm。");
                return;
            }

            var pics = photos.ToList();
            OpenSheet(dry ? "确认试跑" : "核对群聊和消息");
            Text((dry ? "试跑只打开群聊，不填入或发送消息，可能标为已读。" : review ? "逐群确认，由你在 QQ 手动发送。" : "自动发送，无法完整核对时转为手动确认。") + "\n" + (timed ? when.ToString("yyyy-MM-dd HH:mm") + " 开始" : "确认后倒计时 3 秒") + "    间隔 " + delay + " 秒" + (dry ? "" : "    发送时将占用鼠标并覆盖剪贴板。"));
            if (!dry)
            {
                Text("消息预览    " + pics.Count + " 张图", true);
                if (message != "")
                    Text(message);
                foreach (var p in pics)
                {
                    var image = Img(p, 430, 220);
                    image.Margin = new Thickness(0, 5, 0, 8);
                    Sheet.Children.Add(image);
                }
            }

            Text("已选 " + chosen.Count + " 个群    其中 " + chosen.Count(g => !g.Live) + " 个待定位", true);
            if (!dry && chosen.Any(g => g.State == "待核实"))
                Text("包含上次发送结果未确认的群。请核对 QQ 聊天记录，以免重复发送。", true);
            Text(string.Join("\n", chosen.Select(g => (g.Live ? "" : "[待定位]  ") + g.Label)));
            if (chosen.Any(g => !g.Live))
            {
                Text("待定位项目需要先用群号关联 QQ 目录。直接执行将跳过这些项目。");
                ActionBtn("重新采集并关联", () =>
                {
                    CloseSheet();
                    Read(false);
                });
                if (chosen.All(g => !g.Live))
                    return;
            }

            ActionBtn(dry ? "开始试跑" : timed ? "确认定时" : review ? "开始逐群确认" : "确认自动发送", () =>
            {
                CloseSheet();
                if (timed && when <= DateTime.Now)
                {
                    Tell("预定时间已过，请重新设置。");
                    return;
                }

                Store();
                data.Stats.Failures = data.Stats.Skipped = 0;
                foreach (var x in chosen)
                {
                    x.State = "待发";
                    x.Detail = "";
                }

                Refresh();
                Process(delegate (Bridge b)
                {
                    if (timed)
                    {
                        while (DateTime.Now < when)
                        {
                            b.Status("等待 " + when.ToString("MM-dd HH:mm") + " 开始，请保持 QQ 在线");
                            b.Sleep(500);
                        }

                        if ((DateTime.Now - when).TotalSeconds > 30)
                            throw new InvalidOperationException("已错过预定时间，请重新安排。");
                    }
                    else
                        for (int i = 3; i > 0; i--)
                        {
                            b.Status(i + " 秒后开始，请松开鼠标键盘");
                            b.Sleep(1000);
                        }

                    var batch = new Batch();
                    int at = 0;
                    batch.Changed = (g, state, detail, done) => Later(delegate
                    {
                        g.State = state;
                        g.Detail = detail;
                        if (state == "成功" || state == "待核实")
                            g.Chosen = false;
                        if (state == "失败")
                            data.Stats.Failures++;
                        if (state == "跳过")
                            data.Stats.Skipped++;
                        Log(g.Label + "   " + state + " " + detail);
                        if (filter >= 3)
                            Refresh();
                        else
                        {
                            list.Items.Refresh();
                            UpdateCount();
                        }

                        var bar = UI<Border>("Progress");
                        bar.Width = ((Grid)bar.Parent).ActualWidth * done / chosen.Count;
                    });
                    batch.Run(b, chosen, dry, delay * 1000, g =>
                    {
                        at++;
                        var prefix = at + " / " + chosen.Count + "    " + g.Name + "    ";
                        b.Status = s => Later(() =>
                        {
                            if (!b.Paused)
                                Note(prefix + s);
                        });
                        b.Run(client, g, message, pics, review, dry);
                    });
                    last = (dry ? "试跑通过 " : "已处理 ") + batch.Ok + "    失败 " + batch.Failed + "    跳过 " + batch.Skipped + "    待核实 " + batch.Uncertain + (batch.FirstIssue != "" ? "    " + batch.FirstIssue : dry ? "    未发送消息" : "    送达请在 QQ 核实");
                });
            }, true);
        }

        public App(bool test = false)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                win = (Window)XamlReader.Load(stream);
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Brand.png"))
            {
                var mark = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                mark.Freeze();
                UI<Image>("BrandMark").Source = mark;
                win.Icon = mark;
            }

            if (!test)
                options = Options.Load();
            win.MaxHeight = SystemParameters.WorkArea.Height;
            win.MaxWidth = SystemParameters.WorkArea.Width;
            win.MinHeight = Math.Min(win.MinHeight, win.MaxHeight);
            win.MinWidth = Math.Min(win.MinWidth, win.MaxWidth);
            win.SizeChanged += delegate
            {
                bool compact = win.ActualHeight < 685;
                UI<Grid>("Console").RowDefinitions[0].Height = new GridLength(compact ? 54 : 72);
                L("Mode").Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                body.Padding = new Thickness(compact ? 6 : 12);
            };
            if (!test)
            {
                win.SourceInitialized += delegate
                {
                    Desktop();
                };
                win.Closing += (s, e) =>
                {
                    if (busy)
                    {
                        e.Cancel = true;
                        Command(3);
                        return;
                    }

                    Store();
                    if (keys != null)
                        keys.Dispose();
                    if (tray != null)
                    {
                        tray.Visible = false;
                        tray.Dispose();
                    }
                };
            }

            win.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape && Showing)
                {
                    CloseSheet();
                    e.Handled = true;
                }
            };
            body = UI<TextBox>("Body");
            query = UI<TextBox>("Query");
            all = UI<CheckBox>("All");
            list = UI<ListBox>("Groups");
            UI<TextBox>("When").Text = DateTime.Now.AddMinutes(10).ToString("yyyy-MM-dd HH:mm");
            UI<TextBox>("Delay").Text = options.IntervalSeconds.ToString();
            UI<CheckBox>("Review").IsChecked = options.ManualReview;
            Mode();
            for (int i = 0; i < 5; i++)
            {
                int j = i;
                var btn = new Button
                {
                    FontSize = 12,
                    Padding = new Thickness(1, 6, 1, 6),
                    Margin = new Thickness(1, 0, 1, 0)
                };
                btn.Click += delegate
                {
                    filter = j;
                    Refresh();
                };
                UI<System.Windows.Controls.Primitives.UniformGrid>("Filters").Children.Add(btn);
            }

            B("Back").Click += delegate
            {
                CloseSheet();
            };
            B("Help").Click += delegate
            {
                Help();
            };
            B("History").Click += delegate
            {
                Diagnostics();
            };
            B("Keys").Click += delegate
            {
                KeyCenter();
            };
            B("Add").Click += delegate
            {
                AddImages();
            };
            B("Clear").Click += delegate
            {
                if (photos.Any() || body.Text.Length > 0)
                {
                    OpenSheet("清空消息");
                    Text("删除当前文字和图片？");
                    ActionBtn("确定清空", () =>
                    {
                        body.Clear();
                        photos.Clear();
                        RenderPics();
                        CloseSheet();
                    }, true);
                }
            };
            B("Load").Click += delegate
            {
                Read(false);
            };
            B("More").Click += delegate
            {
                Read(true);
            };
            B("Import").Click += delegate
            {
                Import();
            };
            B("Test").Click += delegate
            {
                Start(true);
            };
            int action = 0;
            foreach (string n in new[]
            {
                "Go",
                "Pause",
                "Continue",
                "Stop",
                "Abort"
            }

            )
            {
                int i = action++;
                B(n).Click += delegate
                {
                    Command(i);
                };
            }

            UI<CheckBox>("Review").Click += delegate
            {
                Mode();
            };
            all.Click += delegate
            {
                foreach (Target g in list.Items)
                    g.Chosen = all.IsChecked == true;
                Refresh();
            };
            list.AddHandler(CheckBox.ClickEvent, new RoutedEventHandler((s, e) => Later(() =>
            {
                if (filter == 3)
                    Refresh();
                else
                    UpdateCount();
            })));
            query.TextChanged += delegate
            {
                Refresh();
            };
            body.TextChanged += delegate
            {
                Counts();
            };
            body.PreviewDragOver += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    e.Handled = true;
                }
            };
            body.PreviewDrop += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Handled = true;
                    Files((string[])e.Data.GetData(DataFormats.FileDrop));
                }
            };
            DataObject.AddPastingHandler(body, (s, e) =>
            {
                try
                {
                    if (e.DataObject.GetDataPresent(DataFormats.FileDrop))
                    {
                        e.CancelCommand();
                        Files((string[])e.DataObject.GetData(DataFormats.FileDrop));
                    }
                    else if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText) && Clipboard.ContainsImage())
                    {
                        e.CancelCommand();
                        AddPic(Clipboard.GetImage());
                    }
                }
                catch (Exception ex)
                {
                    e.CancelCommand();
                    Tell(ex.Message);
                }
            });
            Busy(false);
            Refresh();
        }

        [STAThread]
        public static void Main()
        {
            bool single;
            using (var mutex = new Mutex(true, "Local\\QingJian.QQ.Desktop.v2", out single))
            {
                if (!single)
                    return;
                var app = new Application();
                var ui = new App();
                app.Run(ui.win);
            }
        }
    }
}
