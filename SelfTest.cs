using System;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Interop;
using QingJian;

class Offline
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr h, int id);
    static int tests;
    public static void Assert(bool x, string n)
    {
        if (!x)
            throw new Exception(n);
        Console.WriteLine("PASS  " + n);
        tests++;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var app = new Application();
            var c = new Catalog();
            string[] names =
            {
                "周末徒步计划",
                "摄影交流小组",
                "春日读书会",
                "周末徒步计划",
                "羽毛球俱乐部",
                "设计协作组",
                "社区志愿者",
                "通知中心"
            };
            for (int i = 0; i < 132; i++)
            {
                var x = new Target
                {
                    Id = (98000000 + i).ToString(),
                    Name = i < names.Length ? names[i] : "模拟群 " + (i + 1).ToString("D3"),
                    Section = i % 2 == 0 ? "我加入的群" : "我管理的群",
                    Folder = i % 2 + 1,
                    Index = 1 + i / 2,
                    Stamp = Target.Hash("demo" + i),
                    Live = true,
                    Hidden = i % 4 == 2,
                    Chosen = i % 3 == 0
                };
                c.Merge(x);
                c.Merge(x);
                c.Merge(new Target { Id = x.Id, Name = x.Name, Source = "导入" });
            }

            c.Mark();
            Assert(c.Rows.Count == 132 && c.Rows.Count(x => x.Hidden) == 33, "132 groups, 396 observations, 33 hidden");
            Assert(c.Rows.Count(t => t.Duplicate) == 2 && c.Rows[0].Label != c.Rows[3].Label, "same name, different IDs and labels");
            Assert(!c.Rows[0].Accepts(c.Rows[3], c.Rows[3].Id) && c.Rows[3].Accepts(c.Rows[3], c.Rows[3].Id), "reject wrong ID even with identical names");
            var f = new Catalog();
            foreach (int i in new[]
            {
                1,
                2,
                1,
                2
            }

            )
                f.Merge(new Target { Name = "相同", Folder = 1, Section = "甲", Index = i, Stamp = "s" });
            Assert(f.Rows.Count == 2 && f.Rows[0].PathKey != f.Rows[1].PathKey, "stable section/index/fingerprint");
            f.Rows.ForEach(x => x.Live = true);
            Assert(!f.Rows[0].Accepts(f.Rows[1], "") && f.Rows[1].Accepts(f.Rows[1], ""), "fallback checks exact path without group number");
            var promoted = f.Rows[0].Copy();
            promoted.Id = "998822";
            f.Merge(promoted);
            Assert(f.Rows.Count == 2 && f.Rows[0].Id == "998822", "path promoted to ID");
            var csv = Catalog.Parse("group_id,name,section,hidden\r\n123456,\"A,B\",One,1\r\n123456,One,X,0\r\n,NoID,,0\r\n", false);
            var js = Catalog.Parse("[{\"uin\":123456,\"name\":\"A,B\"},{\"uid\":\"xyz\",\"name\":\"C\"}]", true);
            Assert(csv.Rows.Count == 1 && csv.Rows[0].Hidden && csv.Stats.Issues.Count == 1 && js.Rows.Count == 2, "quoted CSV, JSON uin, skip missing UID");
            var aliases = Catalog.Parse("[{\"group_id\":\"123456\",\"name\":\"A\"},{\"uid\":\"ext1\",\"name\":\"B\"},{\"group_id\":\"123456\",\"uid\":\"ext1\",\"name\":\"Best\"}]", true);
            Assert(aliases.Rows.Count == 1 && aliases.Rows[0].Name == "Best", "bridge external UID to existing ID");
            var merged = new Catalog();
            merged.Merge(c.Rows[3]);
            merged.Integrate(c, true);
            Assert(merged.Rows.Count == 132 && merged.Rows.Count(x => x.Live) == 1, "cross-round identity, stale rows disabled");
            var batch = new Batch();
            var got = new List<string>();
            var queue = new List<Target>
            {
                c.Rows[0],
                c.Rows[1],
                c.Rows[0],
                csv.Rows[0],
                c.Rows[3]
            };
            batch.Run(new Bridge(), queue, false, 0, g =>
            {
                if (g == c.Rows[1])
                    throw new Exception("offline");
                got.Add(g.Id);
            });
            Assert(got.SequenceEqual(new[] { "98000000", "98000003" }) && batch.Ok == 2 && batch.Failed == 1 && batch.Skipped == 1, "dedupe dispatch, isolate failure, continue namesakes");
            var testBridge = new Bridge();
            var trial = new Batch();
            var results = new List<string>();
            trial.Changed = (target, status, detail, n) =>
            {
                if (status != "发送中")
                    results.Add(status + " " + detail);
            };
            trial.Run(testBridge, c.Rows.Take(3).ToList(), false, 0, g =>
            {
                if (g == c.Rows[0])
                    testBridge.EnsureBlank(false);
                testBridge.EnsureBlank(true);
                if (g == c.Rows[1])
                {
                    testBridge.Step = SendStep.Submit;
                    throw new InvalidOperationException("输入框没有清空");
                }
            });
            Assert(results[0].Contains("已有草稿") && results[0].Contains("尚未粘贴"), "preserve pre-existing draft and explain block");
            Assert(results[1].StartsWith("待核实") && trial.Uncertain == 1, "do not misreport uncertain send as failed");
            Assert(results[2].StartsWith("成功") && trial.Failed == 1 && trial.Ok == 1 && !testBridge.PendingResult, "continue with next group and reset stage");
            testBridge.Step = SendStep.Manual;
            try
            {
                testBridge.EnsureBlank(false);
                throw new Exception("expected manual check");
            }
            catch (EditorIssue err)
            {
                Assert(err.Message.Contains("点击继续"), "manual confirmation distinguished from pre-existing draft");
            }

            var b = new Bridge();
            int count = 0;
            bool canceled = false;
            var started = new ManualResetEvent(false);
            var second = new ManualResetEvent(false);
            var thread = new Thread(new ThreadStart(delegate
            {
                try
                {
                    new Batch().Run(b, c.Rows, true, 120, x =>
                    {
                        int n = Interlocked.Increment(ref count);
                        if (n == 1)
                        {
                            b.Paused = true;
                            started.Set();
                        }

                        if (n == 2)
                            second.Set();
                    });
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                }
            }));
            thread.IsBackground = true;
            thread.Start();
            started.WaitOne(2000);
            Thread.Sleep(250);
            Assert(count == 1, "pause during batch");
            b.Resume();
            second.WaitOne(2000);
            b.Stop = true;
            thread.Join(2000);
            Assert(count == 2 && canceled, "resume then stop before next target");
            var e = new Bridge
            {
                Paused = true
            };
            e.Abort();
            bool abort = false;
            try
            {
                e.Check();
            }
            catch (OperationCanceledException)
            {
                abort = true;
            }

            Assert(abort && e.Emergency, "emergency abort while paused");
            uint mod, vk;
            Assert(Hotkeys.Parse("Ctrl+Shift+P", out mod, out vk) && mod == 6 && vk == 80 && Hotkeys.Parse("Alt+F12", out mod, out vk) && vk == 123, "combo parser");
            using (var host = new HwndSource(new HwndSourceParameters("QJ-Test") { WindowStyle = 0, Width = 1, Height = 1, ParentWindow = new IntPtr(-3) }))
            {
                bool a = RegisterHotKey(host.Handle, 3001, 0, 119), d = RegisterHotKey(host.Handle, 3002, 0, 120);
                try
                {
                    using (var k = new Hotkeys(host.Handle))
                    {
                        k.Apply(new[] { "F8", "F9", "Ctrl+Shift+P", "Ctrl+Shift+P", "" });
                        Assert(k.Errors >= 3 && k.Status[0].StartsWith("冲突") && k.Status[1].StartsWith("冲突") && k.Status[4].StartsWith("未绑定"), "real F8/F9 conflict, duplicate binding, unbound");
                        k.Apply(new[] { "", "", "", "", "" });
                        var q = new Batch();
                        q.Run(new Bridge(), queue, true, 0, g =>
                        {
                        });
                        Assert(k.Active.All(x => x == null) && q.Ok == 3, "queue works with zero hotkeys");
                    }
                }
                finally
                {
                    if (a)
                        UnregisterHotKey(host.Handle, 3001);
                    if (d)
                        UnregisterHotKey(host.Handle, 3002);
                }
            }

            Assert(Rules.Draft("甲\r\n乙") == Rules.Draft("甲\n乙\n") && Rules.Draft("甲") != Rules.Draft("甲广告"), "draft unchanged");
            new App(true).TestUi(c, args.Length > 0 && args[0] == "--render");
            new App(true).TestDesktop();
            Console.WriteLine("ALL PASS  " + tests);
            return 0;
        }
        catch (Exception err)
        {
            Console.WriteLine(err);
            return 1;
        }
    }
}

namespace QingJian
{
    public partial class App
    {
        public void TestDesktop()
        {
            bool handled = false;
            var wide = IntPtr.Size == 8 ? new IntPtr(0x00007FFF000005DCL) : new IntPtr(-1);
            Hot(IntPtr.Zero, 0x0014, wide, IntPtr.Zero, ref handled);
            Offline.Assert(!handled, "ignore non-hotkey WPARAM during 64-bit startup");
            Hot(IntPtr.Zero, 0x0312, wide, IntPtr.Zero, ref handled);
            Offline.Assert(!handled, "ignore out-of-range hotkey ID without truncation");
            Hot(IntPtr.Zero, 0x0312, new IntPtr(Hotkeys.First + 1), IntPtr.Zero, ref handled);
            Offline.Assert(handled, "dispatch registered hotkey ID");
            new WindowInteropHelper(win).EnsureHandle();
            Desktop();
            try
            {
                KeyCenter();
                Offline.Assert(Sheet.Children.Count >= 7 && tray.Visible, "WPF shell, tray and hotkey center");
                CloseSheet();
                Diagnostics();
                Offline.Assert(Sheet.Children.Count >= 4, "diagnostic overlay");
                CloseSheet();
                Help();
                Offline.Assert(Sheet.Children.Count >= 5, "help overlay");
            }
            finally
            {
                keys.Dispose();
                tray.Visible = false;
                tray.Dispose();
                win.Close();
            }
        }

        public void TestUi(Catalog c, bool render)
        {
            Offline.Assert(win.Icon != null && UI<Image>("BrandMark").Source == win.Icon, "brand icon embedded in window and header");
            data = c;
            Refresh();
            body.Text = "大家好，周六的徒步活动改到上午九点集合。\r\n请记得带水，公园东门见！";
            Offline.Assert(list.Items.Count == 132 && L("Count").Text == "132", "WPF catalog list");
            query.Text = "周末";
            Offline.Assert(list.Items.Count == 2, "name filter");
            query.Clear();
            filter = 2;
            Refresh();
            Offline.Assert(list.Items.Count == 33, "hidden filter");
            filter = 0;
            Refresh();
            Offline.Assert(!Redacted().Contains("周末") && !Redacted().Contains("98000000") && !Redacted().Contains("九点"), "anonymized diagnostics");
            if (render)
            {
                data.Rows[1].State = "成功";
                data.Rows[4].State = "失败";
                data.Rows[5].State = "跳过";
                Refresh();
                L("KeyNote").Text = "5 / 5 生效";
                Note("模拟数据    132 个群    2 个重名群    33 个隐藏群");
                Render(1150, 732, "preview.png");
                Render(950, 567, "small.png");
                Diagnostics();
                Render(1150, 732, "diagnostics.png");
            }
        }

        void Render(int w, int h, string file)
        {
            var v = (Grid)win.Content;
            v.Width = w;
            v.Height = h;
            UI<Grid>("Console").RowDefinitions[0].Height = new GridLength(h < 650 ? 54 : 72);
            L("Mode").Visibility = h < 650 ? Visibility.Collapsed : Visibility.Visible;
            v.Measure(new Size(w, h));
            v.Arrange(new Rect(0, 0, w, h));
            v.UpdateLayout();
            var p = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            p.Render(v);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(p));
            using (var s = File.Create(file))
                encoder.Save(s);
        }
    }
}
