using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using A = System.Windows.Automation.AutomationElement;

namespace QingJian
{
    internal enum SendStep
    {
        Locate,
        Prepare,
        Focus,
        Fill,
        Inspect,
        Manual,
        Submit
    }

    internal sealed class EditorIssue : InvalidOperationException
    {
        internal EditorIssue(string detail) : base(detail)
        {
        }
    }

    public class Client
    {
        public IntPtr Handle;
        public int Pid;
        public A Root;
        public List<Target> Groups;
    }

    public static class Rules
    {
        public static string Clean(string s)
        {
            return (s ?? "").Replace("\u200b", "").Replace("\uFEFF", "").Trim();
        }

        public static bool TitleMatches(string expected, string actual)
        {
            string x = Clean(actual), y = Clean(expected);
            return y.Length > 0 && x == y;
        }

        public static string Draft(string s)
        {
            return (s ?? "").Replace("\r\n", "\n").Replace("\r", "\n").Replace("\u2029", "\n").Replace("\u2028", "\n").Replace("\u00a0", " ").Replace("\uFFFC", "").Replace("\u200b", "").TrimEnd('\n');
        }

        public static bool Has(string s, string token)
        {
            return (" " + s + " ").Contains(" " + token + " ");
        }
    }

    public sealed partial class Bridge
    {
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")]
        static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")]
        static extern IntPtr GetAncestor(IntPtr h, uint f);
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(PT p);
        [DllImport("user32.dll")]
        static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out PT pt);
        [DllImport("user32.dll")]
        static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr extra);
        [DllImport("user32.dll")]
        static extern void keybd_event(byte k, byte s, uint f, UIntPtr extra);
        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]
        static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")]
        static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [StructLayout(LayoutKind.Sequential)]
        struct PT
        {
            public int X, Y;
        }

        public volatile bool Stop, Next, Paused, Emergency, Waiting;
        internal SendStep Step = SendStep.Locate;
        internal bool PasteStarted;
        internal bool PendingResult
        {
            get
            {
                return Step == SendStep.Submit || Step == SendStep.Manual;
            }
        }

        internal void ResetAttempt()
        {
            Step = SendStep.Locate;
            PasteStarted = false;
            Next = false;
            Waiting = false;
        }

        internal void EnsureBlank(bool empty)
        {
            if (empty)
                return;
            if (Step == SendStep.Manual)
                throw new EditorIssue("点击继续后输入框仍有内容，请在 QQ 核实，勿重复发送");
            throw new EditorIssue("QQ 已有草稿，本次未粘贴或发送。请先在 QQ 核对并处理原草稿");
        }

        public bool IsRecovery, Reading;
        public Action ResumeFocus;
        public void Resume()
        {
            if (Waiting)
                Next = true;
            Paused = false;
        }

        public void Abort()
        {
            Emergency = true;
            Stop = true;
            Paused = false;
        }

        public Action<string> Status = delegate
        {
        };
        Client q;
        uint clip;
        public void Sleep(int ms)
        {
            for (int i = 0; i < ms; i += 50)
            {
                Check();
                Thread.Sleep(Math.Min(50, ms - i));
            }

            Check();
        }

        public void Check()
        {
            if (IsRecovery)
                return;
            bool was = false;
            while (Paused && !Stop)
            {
                was = true;
                Thread.Sleep(60);
            }

            if (Stop)
                throw new OperationCanceledException();
            if (was && q != null && ResumeFocus != null)
                ResumeFocus();
        }

        static void Require(bool b, string reason)
        {
            if (!b)
                throw new InvalidOperationException(reason);
        }

        static string Cls(A a)
        {
            return a.Current.ClassName ?? "";
        }

        static string Name(A a)
        {
            return Rules.Clean(a.Current.Name);
        }

        static List<A> By(A a, ControlType t)
        {
            return a.FindAll(TreeScope.Descendants, new PropertyCondition(A.ControlTypeProperty, t)).Cast<A>().ToList();
        }

        static A Exact(A a, string cls)
        {
            return a.FindFirst(TreeScope.Descendants, new PropertyCondition(A.ClassNameProperty, cls));
        }

        static List<A> With(A root, ControlType type, string token)
        {
            var c = new CacheRequest();
            c.Add(A.ClassNameProperty);
            using (c.Activate())
                return By(root, type).Where(x => Rules.Has(x.Cached.ClassName, token)).ToList();
        }

        static A Single(A a, ControlType type, string token)
        {
            var all = With(a, type, token);
            return all.Count == 1 ? all[0] : null;
        }

        static A Contacts(A root)
        {
            return With(root, ControlType.Button, "nav-item").FirstOrDefault(a => Name(a).Contains("联系人"));
        }

        static A Tab(A root)
        {
            return By(root, ControlType.TabItem).FirstOrDefault(x => Rules.Has(Cls(x), "radio-tab__item") && Name(x).Contains("群"));
        }

        static bool Selected(A tab)
        {
            return tab != null && Rules.Has(Cls(tab), "radio-tab__item--selected");
        }

        public static List<Client> Windows()
        {
            var ids = new HashSet<int>(Process.GetProcessesByName("QQ").Select(p => p.Id));
            var windows = new List<Client>();
            EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                int pid;
                GetWindowThreadProcessId(h, out pid);
                if (!ids.Contains(pid) || !IsWindowVisible(h))
                    return true;
                var s = new StringBuilder(128);
                GetClassName(h, s, 128);
                if (s.ToString() == "Chrome_WidgetWin_1")
                    windows.Add(new Client { Pid = pid, Handle = h });
                return true;
            }, IntPtr.Zero);
            return windows;
        }

        void Foreground()
        {
            if (IsRecovery)
                return;
            Check();
            if (!Reading && GetForegroundWindow() != q.Handle)
                Sleep(230);
            int pid;
            GetWindowThreadProcessId(q.Handle, out pid);
            Require(pid == q.Pid && IsWindowVisible(q.Handle) && (Reading || GetForegroundWindow() == q.Handle), "QQ 已切到后台或出现弹窗，已停止。请检查当前草稿。");
        }

        void Activate()
        {
            Check();
            int pid;
            GetWindowThreadProcessId(q.Handle, out pid);
            Require(pid == q.Pid && IsWindowVisible(q.Handle), "原 QQ 窗口已关闭或隐藏，请重新读取群聊。");
            if (IsIconic(q.Handle))
            {
                ShowWindowAsync(q.Handle, 9);
                Sleep(400);
            }

            if (GetForegroundWindow() != q.Handle)
                SetForegroundWindow(q.Handle);
            for (int i = 0; i < 20 && GetForegroundWindow() != q.Handle; i++)
                Sleep(100);
            Foreground();
        }

        A WaitFor(Func<A> locate, string hint, int tries = 28)
        {
            for (int i = 0; i < tries; i++)
            {
                Foreground();
                try
                {
                    var el = locate();
                    if (el != null)
                        return el;
                }
                catch (ElementNotAvailableException)
                {
                }

                Sleep(135);
            }

            throw new InvalidOperationException(hint);
        }

        void Click(A a, bool twice = false)
        {
            Foreground();
            Require(a != null, "找不到目标控件。");
            object direct;
            if (!twice && Rules.Has(Cls(a), "nav-item") && a.TryGetCurrentPattern(TogglePattern.Pattern, out direct))
            {
                Foreground();
                ((TogglePattern)direct).Toggle();
                return;
            }

            if (!twice && Rules.Has(Cls(a), "radio-tab__item") && a.TryGetCurrentPattern(SelectionItemPattern.Pattern, out direct))
            {
                Foreground();
                ((SelectionItemPattern)direct).Select();
                return;
            }

            object pat;
            if (a.TryGetCurrentPattern(ScrollItemPattern.Pattern, out pat))
            {
                ((ScrollItemPattern)pat).ScrollIntoView();
                Sleep(240);
            }

            var b = a.Current.BoundingRectangle;
            Require(!b.IsEmpty && !a.Current.IsOffscreen && b.Width > 2 && b.Height > 2, "QQ 控件在屏幕外，请展开或放大窗口。");
            int x = (int)(b.Left + b.Width / 2), y = (int)(b.Top + b.Height / 2);
            Require(SetCursorPos(x, y), "无法移动到 QQ 控件。");
            Sleep(75);
            PT p;
            GetCursorPos(out p);
            Foreground();
            Require(Math.Abs(p.X - x) <= 1 && Math.Abs(p.Y - y) <= 1, "鼠标已移动，请在操作时暂时松开鼠标。");
            Require(GetAncestor(WindowFromPoint(p), 2) == q.Handle, "QQ 被其他窗口遮挡，请保持主窗口可见。");
            var hit = A.FromPoint(new Point(x, y));
            string hitClass = hit == null ? "" : Cls(hit);
            string targetClass = Cls(a);
            bool ok = false;
            for (int i = 0; hit != null && i < 10; i++, hit = TreeWalker.RawViewWalker.GetParent(hit))
            {
                if (Automation.Compare(hit, a) || (Cls(hit) == targetClass && hit.Current.BoundingRectangle == b))
                {
                    ok = true;
                    break;
                }
            }

            if (!ok && a.Current.BoundingRectangle == b && GetAncestor(WindowFromPoint(p), 2) == q.Handle)
            {
                var actual = A.FromPoint(new Point(x, y));
                for (var parent = TreeWalker.RawViewWalker.GetParent(a); parent != null; parent = TreeWalker.RawViewWalker.GetParent(parent))
                {
                    if (Automation.Compare(parent, actual) && parent.Current.BoundingRectangle.Width <= b.Width * 1.2)
                    {
                        ok = true;
                        break;
                    }

                    if (Automation.Compare(parent, q.Root))
                        break;
                }
            }

            // Chromium sometimes exposes only the top-level View in a point hit test.
            // Restrict the fallback to non-sending controls and recheck the live bounds.
            if (!ok && hitClass == "View" && a.Current.BoundingRectangle == b && !a.Current.IsOffscreen && (Rules.Has(targetClass, "contact-item") || Rules.Has(targetClass, "ExEditor-qq-msg-editor") || Rules.Has(targetClass, "q-collapse-item__header")))
            {
                var r = q.Root.Current.BoundingRectangle;
                ok = r.Contains(x, y) && GetAncestor(WindowFromPoint(p), 2) == q.Handle;
            }

            Require(ok, "QQ 界面已变化，请关闭浮层后重试。控件类型 " + targetClass + " / " + hitClass);
            for (int i = 0; i < (twice ? 2 : 1); i++)
            {
                Foreground();
                GetCursorPos(out p);
                Require(Math.Abs(p.X - x) <= 1 && Math.Abs(p.Y - y) <= 1 && GetAncestor(WindowFromPoint(p), 2) == q.Handle, "鼠标移动或窗口被遮挡，操作已停止。");
                mouse_event(2, 0, 0, 0, UIntPtr.Zero);
                mouse_event(4, 0, 0, 0, UIntPtr.Zero);
                if (twice && i == 0)
                    Sleep(55);
            }
        }

        A Editor()
        {
            return Single(q.Root, ControlType.Group, "ExEditor-qq-msg-editor");
        }

        A Verify(string name, bool empty)
        {
            Foreground();
            var h = Exact(q.Root, "chat-header__contact-name");
            if (activeHeader != null)
                Require(h != null && Automation.Compare(activeHeader, h), "会话控件发生变化，拒绝继续。");
            Require(h != null && Rules.TitleMatches(name, Name(h)) && Tab(q.Root) == null, "当前聊天标题不匹配，已停止。");
            Require(Exact(q.Root, "group-box__toggle") != null || Single(q.Root, ControlType.Group, "group-box") != null, "未能确认当前是群聊，已停止。请展开 QQ 主窗口。");
            var ed = Editor();
            if (ed == null || ed.Current.IsOffscreen || !ed.Current.IsEnabled)
                throw new EditorIssue("未找到可用的输入框，请检查 QQ 窗口布局和群发言权限");
            if (empty)
                EnsureBlank(Rules.Has(Cls(ed), "is-empty"));
            Foreground();
            return ed;
        }

        A Ready(string name)
        {
            Step = SendStep.Prepare;
            // Wait out editor replacement on a conversation change without touching the draft.
            for (int i = 0; i < 9; i++)
            {
                try
                {
                    return Verify(name, true);
                }
                catch (EditorIssue)
                {
                    Sleep(140);
                }
                catch (ElementNotAvailableException)
                {
                    Sleep(140);
                }
            }

            return Verify(name, true);
        }

        bool Focused(A ed)
        {
            var focused = A.FocusedElement;
            return ed.Current.HasKeyboardFocus || (focused != null && Automation.Compare(focused, ed));
        }

        void FocusEmpty(string name)
        {
            Step = SendStep.Focus;
            var ed = Verify(name, true);
            if (!Focused(ed))
                Click(ed);
            for (int i = 0; i < 10; i++)
            {
                Sleep(115);
                ed = Verify(name, true);
                if (Focused(ed))
                    return;
                if (i == 4)
                    try
                    {
                        ed.SetFocus();
                    }
                    catch (InvalidOperationException)
                    {
                    }
            }

            throw new EditorIssue("QQ 输入框未获得焦点，尚未粘贴。请关闭遮挡窗口");
        }

        void Paste(string group, Action put)
        {
            Check();
            bool set = false;
            for (int i = 0; i < 6 && !set; i++)
                try
                {
                    put();
                    set = true;
                }
                catch (COMException)
                {
                    Sleep(100);
                }

            Require(set, "剪贴板被占用，请关闭其他剪贴板工具后重试。");
            clip = GetClipboardSequenceNumber();
            var ed = Verify(group, !PasteStarted);
            if (!Focused(ed))
                throw new EditorIssue("准备粘贴时输入框失去焦点，请检查 QQ 草稿");
            Require(clip == GetClipboardSequenceNumber(), "剪贴板内容发生变化，已停止。");
            foreach (int k in new[]
            {
                16,
                17,
                18,
                91,
                92
            }

            )
                Require(GetAsyncKeyState(k) >= 0, "请松开键盘上的修饰键。");
            Foreground();
            PasteStarted = true;
            keybd_event(17, 0, 0, UIntPtr.Zero);
            try
            {
                keybd_event(86, 0, 0, UIntPtr.Zero);
                keybd_event(86, 0, 2, UIntPtr.Zero);
            }
            finally
            {
                keybd_event(17, 0, 2, UIntPtr.Zero);
            }
        }

        static bool CorrectDraft(A ed, string message, int pictures)
        {
            if (Rules.Has(Cls(ed), "is-empty"))
                return false;
            object pat;
            if (!ed.TryGetCurrentPattern(TextPattern.Pattern, out pat))
                return false;
            var raw = ((TextPattern)pat).DocumentRange.GetText(-1);
            if (Rules.Draft(raw) != Rules.Draft(message))
                return false;
            return pictures == 0 ? By(ed, ControlType.Image).Count == 0 : By(ed, ControlType.Image).Count == pictures || raw.Count(x => x == '\uFFFC') == pictures;
        }

        public void Run(Client client, Target goal, string message, List<BitmapSource> pics, bool review, bool dry)
        {
            q = client;
            Status("正在按唯一标识核对群资料");
            string group = Open(goal);
            if (dry)
                return;
            Status("正在填入图文");
            FocusEmpty(group);
            Step = SendStep.Fill;
            if (message.Length > 0)
            {
                Paste(group, () => Clipboard.SetText(message, TextDataFormat.UnicodeText));
                Sleep(450);
                Require(!Rules.Has(Cls(Verify(group, false)), "is-empty"), "QQ 没有接收文字，请检查输入框。");
            }

            foreach (var pic in pics)
            {
                Paste(group, () => Clipboard.SetImage(pic));
                Sleep(850);
                Require(!Rules.Has(Cls(Verify(group, false)), "is-empty"), "图片没有进入草稿，请在 QQ 检查。");
            }

            Step = SendStep.Inspect;
            Sleep(350);
            var ed = Verify(group, false);
            bool correct = false;
            try
            {
                correct = CorrectDraft(ed, message, pics.Count);
            }
            catch (InvalidOperationException)
            {
            }

            if (review || !correct)
            {
                Step = SendStep.Manual;
                Next = false;
                Waiting = true;
                Status((review ? "逐群确认" : "QQ 无法完整回读图文，已改为逐群确认") + "  ·  在 QQ 核对并手动发送，清空后点「继续」");
                try
                {
                    while (!Next)
                    {
                        Sleep(120);
                    }
                }
                finally
                {
                    Waiting = false;
                }

                Sleep(220);
                Activate();
                Verify(group, true);
                return;
            }

            var send = Exact(q.Root, "send-msg");
            object invoke;
            Require(send != null && send.Current.IsEnabled && !send.Current.IsOffscreen, "QQ 发送按钮不可用。");
            if (!send.TryGetCurrentPattern(InvokePattern.Pattern, out invoke))
                throw new InvalidOperationException("无法调用 QQ 发送按钮，请选逐群确认。");
            Require(CorrectDraft(Verify(group, false), message, pics.Count), "发送前草稿发生变化，已停止。");
            Foreground();
            Check();
            Step = SendStep.Submit;
            ((InvokePattern)invoke).Invoke();
            Sleep(380);
            WaitFor(() =>
            {
                var input = Verify(group, false);
                return Rules.Has(Cls(input), "is-empty") ? input : null;
            }, "已点击发送，但输入框没有清空。请在 QQ 核实，不会自动重试。", 20);
        }
    }
}
