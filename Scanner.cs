using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using System.Threading;
using System.Runtime.InteropServices;
using A = System.Windows.Automation.AutomationElement;

namespace QingJian
{
    public sealed partial class Bridge
    {
        sealed class FolderInfo
        {
            internal A Header;
            internal string Label;
            internal int Total, Number;
            internal bool WasOpen;
        }

        A activeHeader;
        const string head = "q-collapse-item__header";
        public Client Connect()
        {
            var ws = Windows();
            Require(ws.Count > 0, "请打开 QQ 主窗口。");
            foreach (var w in ws)
                try
                {
                    w.Root = A.FromHandle(w.Handle);
                }
                catch (ElementNotAvailableException)
                {
                }

            for (int i = 0; i < 10; i++)
            {
                var main = new List<Client>();
                foreach (var w in ws)
                    try
                    {
                        if (w.Root != null && Contacts(w.Root) != null)
                            main.Add(w);
                    }
                    catch (ElementNotAvailableException)
                    {
                    }

                if (main.Count > 1)
                    main = main.Where(w => Selected(Tab(w.Root))).ToList();
                if (main.Count == 1)
                {
                    q = main[0];
                    ResumeFocus = Activate;
                    return q;
                }

                Sleep(250);
            }

            throw new InvalidOperationException("请只在一个 QQ 窗口显示「联系人 → 群聊」。");
        }

        void Navigate()
        {
            Activate();
            q.Root = A.FromHandle(q.Handle);
            ResumeFocus = Activate;
            WaitFor(() => Contacts(q.Root), "无法连接 QQ 主窗口。");
            A tab = Tab(q.Root);
            if (tab == null)
            {
                Click(Contacts(q.Root));
                Sleep(350);
                tab = WaitFor(() => Tab(q.Root), "无法切到联系人。");
            }

            if (!Selected(tab))
            {
                Click(tab);
                Sleep(400);
            }

            WaitFor(() => Selected(Tab(q.Root)) ? ListBox() : null, "请进入 QQ 群聊列表。");
            Sleep(220);
        }

        A ListBox()
        {
            return Single(q.Root, ControlType.Pane, "contact-list");
        }

        static bool Expanded(A item)
        {
            object pat;
            if (!item.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out pat))
                throw new InvalidOperationException("分组未提供展开状态，无法安全恢复。");
            return ((ExpandCollapsePattern)pat).Current.ExpandCollapseState == ExpandCollapseState.Expanded;
        }

        List<FolderInfo> Folders()
        {
            var list = new List<FolderInfo>();
            foreach (var a in With(q.Root, ControlType.Button, head))
            {
                string label = Name(a);
                var m = Regex.Match(label, @"(?:\s+|[（(])(?:\d+[/／])?(\d+)[）)]?$");
                int count;
                if (!m.Success || !int.TryParse(m.Groups[1].Value, out count))
                    count = -1;
                list.Add(new FolderInfo { Header = a, Label = m.Success ? label.Substring(0, m.Index).Trim() : label, Total = count, Number = list.Count + 1, WasOpen = Expanded(a) });
            }

            Require(list.Count > 0, "QQ 未提供群分组，检查当前标签页。");
            return list;
        }

        A Resolve(FolderInfo f)
        {
            try
            {
                if (Cls(f.Header).Contains(head) && Name(f.Header).StartsWith(f.Label, StringComparison.Ordinal))
                    return f.Header;
            }
            catch (ElementNotAvailableException)
            {
            }

            var x = Folders().SingleOrDefault(i => i.Number == f.Number && i.Label == f.Label);
            Require(x != null, "分组发生变化，请重新读取。");
            return f.Header = x.Header;
        }

        void SetFolder(FolderInfo f, bool open)
        {
            Check();
            var a = Resolve(f);
            if (Expanded(a) == open)
                return;
            Foreground();
            var p = (ExpandCollapsePattern)a.GetCurrentPattern(ExpandCollapsePattern.Pattern);
            if (open)
                p.Expand();
            else
                p.Collapse();
            Sleep(170);
            for (int n = 0; n < 10; n++)
            {
                if (Expanded(Resolve(f)) == open)
                    return;
                Sleep(90);
            }

            throw new InvalidOperationException("分组展开或折叠失败");
        }

        ScrollPattern Scroll()
        {
            object obj;
            var list = ListBox();
            return list != null && list.TryGetCurrentPattern(ScrollPattern.Pattern, out obj) ? (ScrollPattern)obj : null;
        }

        double Percent()
        {
            var sc = Scroll();
            return sc == null ? 0 : Math.Max(0, sc.Current.VerticalScrollPercent);
        }

        void Seek(double value)
        {
            var s = Scroll();
            if (s == null || !s.Current.VerticallyScrollable)
                return;
            double pc = Math.Max(0, Math.Min(value, 100));
            if (Math.Abs(s.Current.VerticalScrollPercent - pc) < .03)
                return;
            Foreground();
            s.SetScrollPercent(ScrollPattern.NoScroll, pc);
            Sleep(180);
        }

        static A[] Buttons(A root)
        {
            var req = new CacheRequest();
            req.Add(A.ClassNameProperty);
            req.Add(A.BoundingRectangleProperty);
            using (req.Activate())
                return root.FindAll(TreeScope.Descendants, new PropertyCondition(A.ControlTypeProperty, ControlType.Button)).Cast<A>().ToArray();
        }

        static string Key(A a)
        {
            return a.Cached.ClassName ?? "";
        }

        static string RowName(A row)
        {
            var text = row.FindFirst(TreeScope.Descendants, new PropertyCondition(A.ControlTypeProperty, ControlType.Text));
            var n = text == null ? "" : Name(text);
            return n == "" ? Name(row) : n;
        }

        sealed class Page
        {
            internal List<Target> Rows = new List<Target>();
            internal double At, View, Offset;
            internal string Signature
            {
                get
                {
                    return Math.Round(At, 2) + "|" + string.Join(",", Rows.Select(i => i.PathKey));
                }
            }
        }

        Page PageAt(FolderInfo f)
        {
            var p = new Page();
            var box = ListBox();
            Require(box != null, "群列表不可用");
            object pattern;
            var rect = box.Current.BoundingRectangle;
            if (box.TryGetCurrentPattern(ScrollPattern.Pattern, out pattern))
            {
                var sc = ((ScrollPattern)pattern).Current;
                p.At = Math.Max(0, sc.VerticalScrollPercent);
                p.View = sc.VerticalViewSize;
                if (p.View > 0)
                    p.Offset = rect.Height * (100 / p.View - 1) * p.At / 100;
            }

            var bs = Buttons(q.Root);
            int folder = 0;
            double baseY = 0;
            foreach (var a in bs)
            {
                if (Rules.Has(Key(a), head))
                {
                    folder++;
                    baseY += a.Cached.BoundingRectangle.Height;
                    continue;
                }

                if (folder != f.Number || !Rules.Has(Key(a), "contact-item"))
                    continue;
                var r = a.Cached.BoundingRectangle;
                if (r.IsEmpty || r.Height < 1)
                    continue;
                int index = (int)Math.Round((r.Top - rect.Top + p.Offset - baseY) / r.Height) + 1;
                if (index < 1)
                    continue;
                string n = RowName(a);
                if (n == "")
                    continue;
                var t = new Target
                {
                    Section = f.Label,
                    Folder = f.Number,
                    Index = index,
                    Name = n,
                    Row = a,
                    Live = true,
                    Source = "QQ 群聊",
                    Position = p.At,
                    Hidden = !f.WasOpen || Regex.IsMatch(f.Label, "隐藏|折叠|不常用")
                };
                t.Stamp = Target.Hash(n + "\n" + a.Current.AutomationId + "\n" + a.Current.HelpText);
                p.Rows.Add(t);
            }

            return p;
        }

        Page Stable(FolderInfo f)
        {
            string sig = null;
            for (int i = 0; i < 9; i++)
            {
                Foreground();
                try
                {
                    var cur = PageAt(f);
                    if (sig == cur.Signature && (cur.Rows.Count > 0 || i >= 4))
                        return cur;
                    sig = cur.Signature;
                }
                catch (ElementNotAvailableException)
                {
                    sig = null;
                }
                catch (COMException)
                {
                    sig = null;
                }

                Sleep(110);
            }

            throw new InvalidOperationException("虚拟列表未稳定");
        }

        bool Advance(Page p)
        {
            if (p.At >= 99.97)
                return false;
            var s = Scroll();
            if (s != null && p.View > 0 && p.View < 100)
            {
                Seek(Math.Min(100, p.At + Math.Max(.08, 72 * p.View / (100 - p.View))));
            }
            else if (p.Rows.Any())
            {
                object z;
                if (!p.Rows.Last().Row.TryGetCurrentPattern(ScrollItemPattern.Pattern, out z))
                    return false;
                Foreground();
                ((ScrollItemPattern)z).ScrollIntoView();
                Sleep(220);
            }
            else
                return false;
            return true;
        }

        static string ProfileId(A root)
        {
            for (int i = 0; i < 5; i++)
                try
                {
                    return ReadId(root);
                }
                catch (COMException)
                {
                    Thread.Sleep(60);
                }
                catch (ElementNotAvailableException)
                {
                    Thread.Sleep(60);
                }

            return "";
        }

        static string ReadId(A root)
        {
            var req = new CacheRequest();
            req.Add(A.NameProperty);
            List<A> texts;
            using (req.Activate())
                texts = By(root, ControlType.Text);
            for (int i = 0; i < texts.Count; i++)
            {
                string s;
                try
                {
                    s = Rules.Clean(texts[i].Cached.Name);
                }
                catch (COMException)
                {
                    continue;
                }
                catch (ElementNotAvailableException)
                {
                    continue;
                }

                if (!Regex.IsMatch(s, @"^群号\s*[:：]?\s*\d*$"))
                    continue;
                string n = Regex.Match(s, @"\d+").Value;
                if (n == "" && i + 1 < texts.Count)
                    n = Rules.Clean(texts[i + 1].Cached.Name);
                return Target.Valid(n) ? n : "";
            }

            return "";
        }

        static bool IsSelected(A r)
        {
            return Rules.Has(Cls(r), "list-item--selected");
        }

        string SelectProfile(Target t)
        {
            Foreground();
            var a = t.Row;
            Require(a != null && RowName(a) == t.Name, "群行已变化");
            bool prior = IsSelected(a);
            string before = ProfileId(q.Root);
            if (!prior)
            {
                object z;
                Foreground();
                if (a.TryGetCurrentPattern(TogglePattern.Pattern, out z))
                    ((TogglePattern)z).Toggle();
                else if (a.TryGetCurrentPattern(InvokePattern.Pattern, out z))
                    ((InvokePattern)z).Invoke();
                else
                    throw new InvalidOperationException("群行不支持资料选择");
                Sleep(160);
            }

            string prev = null;
            int streak = 0;
            for (int i = 0; i < 12; i++)
            {
                Foreground();
                string id = ProfileId(q.Root);
                if (IsSelected(a) && id != "" && RowName(a) == t.Name)
                {
                    streak = prev == id ? streak + 1 : 1;
                    prev = id;
                    if (streak >= 2 && (prior || id != before || i >= 10))
                        return id;
                }

                Sleep(95);
            }

            Require(IsSelected(a) && RowName(a) == t.Name, "群资料与目标行不同步");
            return "";
        }

        void Walk(FolderInfo f, Catalog result, Func<Target, bool> accept)
        {
            var positions = new HashSet<int>();
            var seen = new HashSet<string>();
            var visited = new HashSet<string>();
            int nochange = 0;
            int cap = Math.Max(100, Math.Min(5000, f.Total > 0 ? f.Total + 12 : 1000));
            for (int round = 0; round < cap; round++)
            {
                var p = Stable(f);
                if (!visited.Add(p.Signature))
                {
                    if (++nochange >= 4)
                        break;
                }
                else
                    nochange = 0;
                if (result != null)
                {
                    result.Stats.Pages++;
                    result.Stats.Raw += p.Rows.Count;
                }

                bool moved = false;
                foreach (var t in p.Rows)
                {
                    if (seen.Contains(t.PathKey))
                        continue;
                    Check();
                    try
                    {
                        if (accept(t))
                            return;
                        seen.Add(t.PathKey);
                        positions.Add(t.Index);
                        nochange = 0;
                    }
                    catch (ElementNotAvailableException)
                    {
                        moved = true;
                        break;
                    }
                    catch (COMException)
                    {
                        moved = true;
                        break;
                    }
                }

                if (moved)
                    continue;
                if (p.View <= 0 && p.Rows.Count > 0 && p.Rows.Count >= f.Total && f.Total > 0)
                    break;
                if (Math.Abs(Percent() - p.At) > .1)
                    continue;
                if (f.Total > 0 && seen.Count >= f.Total && p.At > 99.9)
                    break;
                if (!Advance(p))
                    break;
                if (p.At < 99.9 && p.Rows.Count > 0 && Math.Abs(Percent() - p.At) < .03)
                {
                    object pat;
                    if (p.Rows.Last().Row.TryGetCurrentPattern(ScrollItemPattern.Pattern, out pat))
                    {
                        Foreground();
                        ((ScrollItemPattern)pat).ScrollIntoView();
                        Sleep(200);
                    }
                }
            }

            if (result != null && f.Total > positions.Count)
            {
                var gaps = Enumerable.Range(1, f.Total).Where(k => !positions.Contains(k)).ToList();
                foreach (int k in gaps)
                {
                    Seek(k <= 5 ? 0 : 100.0 * (k - 1) / Math.Max(1, f.Total - 1));
                    Sleep(180);
                    var pg = Stable(f);
                    result.Stats.Pages++;
                    result.Stats.Raw += pg.Rows.Count;
                    var row = pg.Rows.FirstOrDefault(x => x.Index == k);
                    if (row != null && !seen.Contains(row.PathKey))
                    {
                        accept(row);
                        seen.Add(row.PathKey);
                        positions.Add(row.Index);
                    }
                }
            }

            if (result != null && f.Total > positions.Count)
                result.Stats.Issue("分组标称数量大于已定位行数");
        }

        public Catalog Scan()
        {
            if (q == null)
                Connect();
            if (!Selected(Tab(q.Root)))
                Navigate();
            Reading = true;
            ResumeFocus = null;
            var result = new Catalog();
            var folders = Folders();
            var stats = result.Stats;
            stats.Expected = folders.Sum(f => Math.Max(f.Total, 0));
            stats.Collapsed = folders.Count(f => !f.WasOpen);
            double orig = Percent();
            try
            {
                foreach (var f in folders)
                    SetFolder(f, false);
                foreach (var f in folders)
                {
                    if (f.Total == 0)
                        continue;
                    Status("正在扫描分组 " + f.Number + " / " + folders.Count + "    已定位 " + result.Rows.Count);
                    try
                    {
                        SetFolder(f, true);
                        Sleep(380);
                        Seek(0);
                        Sleep(200);
                        Walk(f, result, t =>
                        {
                            Status("分组 " + f.Number + " / " + folders.Count + "    核对群资料 " + (result.Rows.Count + 1) + " / " + stats.Expected);
                            try
                            {
                                t.Id = SelectProfile(t);
                            }
                            catch (ElementNotAvailableException)
                            {
                                throw;
                            }
                            catch (InvalidOperationException)
                            {
                                stats.Issue("资料未就绪，使用分组路径");
                            }

                            if (t.Id == "")
                                stats.ReadNoId++;
                            if (t.Id != "" && result.Rows.Any(x => x.Id == t.Id && x.PathKey != t.PathKey))
                                stats.Repeated++;
                            stats.Located++;
                            var saved = t.Copy();
                            saved.Row = null;
                            result.Merge(saved);
                            return false;
                        });
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception e)
                    {
                        stats.Issue("分组 " + f.Number + " 采集未完成 · " + e.GetType().Name);
                    }
                    finally
                    {
                        if (!Stop)
                            SetFolder(f, false);
                    }
                }
            }
            finally
            {
                if (!Emergency)
                {
                    IsRecovery = true;
                    try
                    {
                        foreach (var f in folders)
                            try
                            {
                                if (Emergency)
                                    break;
                                SetFolder(f, f.WasOpen);
                                if (Expanded(Resolve(f)) == f.WasOpen)
                                    stats.Restored++;
                            }
                            catch
                            {
                                stats.Issue("恢复分组状态失败");
                            }

                        try
                        {
                            if (!Emergency && (orig > 0 || folders.Any(f => f.WasOpen)))
                                Seek(orig);
                        }
                        catch
                        {
                            stats.Issue("恢复列表滚动位置失败");
                        }
                    }
                    finally
                    {
                        IsRecovery = false;
                    }
                }
            }

            Reading = false;
            stats.Missing = Math.Max(0, stats.Expected - stats.Located);
            result.Mark();
            return result;
        }

        public Catalog Supplement()
        {
            if (q == null)
                Connect();
            var c = new Catalog();
            var rows = With(q.Root, ControlType.Button, "contact-item").Where(x => IsSelected(x)).ToList();
            if (rows.Count == 1 && Selected(Tab(q.Root)))
            {
                string id = ProfileId(q.Root);
                if (id != "")
                {
                    c.Stats.Raw++;
                    c.Merge(new Target { Id = id, Name = RowName(rows[0]), Source = "群资料" });
                }
            }

            var req = new CacheRequest();
            req.Add(A.ClassNameProperty);
            List<A> nodes;
            using (req.Activate())
                nodes = q.Root.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition).Cast<A>().ToList();
            foreach (var el in nodes.Where(x => Regex.IsMatch(Key(x), @"(?:search.*(?:item|result)|group-manage.*item|group-search.*row)")))
            {
                var fields = By(el, ControlType.Text).Select(Name).ToArray();
                if (fields.Length > 12)
                    continue;
                var ids = Regex.Matches(string.Join(" ", fields), @"群号\s*[:：]?\s*([1-9]\d{3,14})\b");
                if (ids.Count != 1)
                    continue;
                var m = ids[0];
                string label = fields.FirstOrDefault(v => !v.Contains("群号") && !Target.Valid(v) && v != "群聊");
                if (string.IsNullOrEmpty(label))
                    continue;
                c.Stats.Raw++;
                c.Merge(new Target { Id = m.Groups[1].Value, Name = label, Source = "QQ 搜索" });
            }

            if (c.Rows.Count == 0)
                c.Stats.Issue("当前页没有可核验的群号，请从群资料或文件补充");
            c.Mark();
            return c;
        }

        internal A Locate(Target goal, out Target found)
        {
            var folders = Folders();
            var f = folders.SingleOrDefault(x => x.Number == goal.Folder && x.Label == goal.Section);
            Require(goal.Live && f != null, "本轮未确认路径，请重新采集");
            foreach (var h in folders)
                SetFolder(h, h == f);
            Seek(goal.Position);
            found = null;
            Target resolved = null;
            var page = Stable(f);
            var matches = page.Rows.Where(x => x.PathKey == goal.PathKey).ToList();
            if (matches.Count == 1)
            {
                var row = matches[0];
                var id = SelectProfile(row);
                if (goal.Accepts(row, id))
                {
                    row.Id = id;
                    found = row;
                }
            }

            if (found == null && goal.Id != "")
            {
                Seek(0);
                Walk(f, null, x =>
                {
                    var id = SelectProfile(x);
                    if (!goal.Accepts(x, id))
                        return false;
                    x.Id = id;
                    resolved = x;
                    return true;
                });
                found = resolved;
            }

            Require(found != null, "无法核对目标群号或路径，已隔离此目标");
            Require(IsSelected(found.Row) && RowName(found.Row) == found.Name, "资料选择已变化");
            Require(ProfileId(q.Root) == goal.Id, "群号复核不一致");
            var button = Single(q.Root, ControlType.Button, "profile__contact-chat");
            Require(button != null, "资料页没有聊天入口");
            return button;
        }

        string Open(Target goal)
        {
            activeHeader = null;
            Require(q != null, "请先执行全量采集");
            Navigate();
            Target found;
            var button = Locate(goal, out found);
            object invoke;
            Foreground();
            Require(IsSelected(found.Row) && ProfileId(q.Root) == goal.Id, "群资料发生变化");
            Foreground();
            if (button.TryGetCurrentPattern(InvokePattern.Pattern, out invoke))
                ((InvokePattern)invoke).Invoke();
            else
                Click(button);
            Sleep(350);
            activeHeader = WaitFor(() =>
            {
                var h = Exact(q.Root, "chat-header__contact-name");
                return h != null && Rules.TitleMatches(found.Name, Name(h)) && Tab(q.Root) == null ? h : null;
            }, "进入聊天后标题校验失败");
            Sleep(250);
            Ready(found.Name);
            return found.Name;
        }
    }
}
