using System;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using A = System.Windows.Automation.AutomationElement;

namespace QingJian
{
    public class Target
    {
        public string Name { get; set; }
        public string Section { get; set; }

        public string Id = "", External = "", Stamp = "", Source = "";
        public int Index, Folder;
        public bool Hidden, Live, Duplicate;
        public bool Chosen { get; set; }
        public string State { get; set; }
        public string Detail { get; set; }

        public A Row;
        public double Position;
        public Target()
        {
            Name = Section = Detail = "";
            State = "待发";
        }

        public static string Hash(string s)
        {
            using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").Substring(0, 24);
        }

        public string PathKey
        {
            get
            {
                return Folder > 0 && Index > 0 && Stamp != "" ? "p:" + Hash(Section + "\n" + Folder + "\n" + Index + "\n" + Stamp) : "";
            }
        }

        public string Uid
        {
            get
            {
                return Id != "" ? "g:" + Id : PathKey != "" ? PathKey : External == "" ? "" : Regex.IsMatch(External, @"^p:[0-9A-F]{24}$") ? External : "x:" + External;
            }
        }

        public string Hint
        {
            get
            {
                return (Id == "" ? "UID " + Hash(Uid).Substring(0, 8) : Id) + "   ·   " + (Section == "" ? Source : Section) + (Index > 0 ? "  #" + Index : "");
            }
        }

        public string Label
        {
            get
            {
                return Name + "   /   " + Hint;
            }
        }

        public string Tags
        {
            get
            {
                return (Duplicate ? "重名  " : "") + (Hidden ? "隐藏  " : "") + (!Live ? "待定位" : "");
            }
        }

        public string Tone
        {
            get
            {
                return State == "失败" ? "#FF8799" : State == "跳过" || State == "待核实" ? "#FEC583" : State == "成功" || State == "试跑通过" ? "#52E7BA" : State == "发送中" ? "#61D7FF" : "#A1B7CA";
            }
        }

        public bool Accepts(Target current, string verifiedId)
        {
            if (!Live || current == null || !current.Live)
                return false;
            if (Id != "")
                return Id == verifiedId;
            return verifiedId == "" && PathKey != "" && current.PathKey == PathKey;
        }

        public Target Copy()
        {
            return (Target)MemberwiseClone();
        }

        public static bool Valid(string id)
        {
            return Regex.IsMatch(id ?? "", @"^[1-9][0-9]{3,14}$");
        }
    }

    public sealed class Stats
    {
        public int Located, Repeated, Raw, Expected, Pages, Missing, Failures, Skipped, Collapsed, ReadNoId, Restored;
        public List<string> Issues = new List<string>();
        public void Issue(string code)
        {
            Issues.Add(code);
        }

        public string Report(List<Target> rows)
        {
            var text = new StringBuilder();
            text.AppendLine("原始抓取 " + Raw + "    去重后 " + rows.Count + "    重名群 " + rows.Count(g => g.Duplicate) + "    隐藏或折叠 " + rows.Count(g => g.Hidden));
            text.AppendLine("分组标称合计 " + Expected + "    遍历页数 " + Pages + "    折叠分组 " + Collapsed + "    已恢复分组 " + Restored);
            text.AppendLine("核对位置 " + Located + "    跨位置同号 " + Repeated);
            text.AppendLine("缺口 " + Missing + "    缺少群号 " + rows.Count(x => x.Id == "") + "    待定位 " + rows.Count(x => !x.Live) + "    待核实 " + rows.Count(x => x.State == "待核实") + "    失败 " + Failures + "    跳过 " + Skipped);
            foreach (var g in Issues.GroupBy(x => x))
                text.AppendLine(g.Key + "  × " + g.Count());
            return text.ToString();
        }
    }

    public sealed class Catalog
    {
        public List<Target> Rows = new List<Target>();
        public Stats Stats = new Stats();
        public void Merge(Target n)
        {
            if (n.Uid == "" || n.Name == "")
            {
                Stats.Issue("无唯一标识或缺少名称");
                return;
            }

            var match = Rows.FirstOrDefault(x => x.Uid == n.Uid);
            if (match == null && n.External != "")
                match = Rows.FirstOrDefault(x => x.External == n.External && (n.Id == "" || x.Id == "" || x.Id == n.Id));
            if (match == null && n.PathKey != "")
                match = Rows.FirstOrDefault(x => (x.PathKey == n.PathKey || x.Uid == n.PathKey) && (n.Id == "" || x.Id == "" || x.Id == n.Id));
            if (match == null && n.Id == "" && n.Uid.StartsWith("p:"))
                match = Rows.FirstOrDefault(x => x.PathKey == n.Uid);
            if (match == null)
            {
                Rows.Add(n.Copy());
                return;
            }

            if (match.Id == "")
                match.Id = n.Id;
            if (match.External == "")
                match.External = n.External;
            if (n.Live && (!match.Live || match.PathKey == ""))
            {
                match.Live = true;
                match.Folder = n.Folder;
                match.Index = n.Index;
                match.Stamp = n.Stamp;
                match.Name = n.Name;
                match.Position = n.Position;
                match.Section = n.Section;
                match.Source = n.Source;
            }
            else if (!match.Live)
            {
                if (n.Name.Length > match.Name.Length)
                    match.Name = n.Name;
                if (n.Section.Length > match.Section.Length)
                    match.Section = n.Section;
            }

            match.Hidden |= n.Hidden;
            match.Chosen |= n.Chosen;
            if (match.Id != "" && (match.PathKey != "" || match.External != ""))
            {
                foreach (var alias in Rows.Where(x => x != match && x.Id == "" && ((match.PathKey != "" && (x.PathKey == match.PathKey || x.Uid == match.PathKey)) || (match.External != "" && x.External == match.External))).ToList())
                {
                    match.Chosen |= alias.Chosen;
                    match.Hidden |= alias.Hidden;
                    Rows.Remove(alias);
                }
            }
        }

        public void Mark()
        {
            foreach (var set in Rows.GroupBy(x => x.Name))
            {
                var dup = set.Count() > 1;
                foreach (var t in set)
                    t.Duplicate = dup;
            }
        }

        public List<Target> Queue()
        {
            return Rows.Where(i => i.Chosen).GroupBy(x => x.Uid).Select(x => x.First()).ToList();
        }

        public void Integrate(Catalog previous, bool newScan)
        {
            foreach (var old in previous.Rows)
            {
                var copy = old.Copy();
                if (newScan)
                    copy.Live = false;
                if (newScan && !Rows.Any(x => x.Uid == old.Uid) && old.Live)
                {
                    copy.State = "跳过";
                    copy.Detail = "本轮未找到原目标";
                    copy.Chosen = false;
                    Stats.Issue("上轮目标本轮未找到");
                }

                Merge(copy);
            }

            Mark();
        }

        public static IEnumerable<string[]> Csv(string text)
        {
            var fields = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '"')
                {
                    if (quoted && i + 1 < text.Length && text[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                        quoted = !quoted;
                }
                else if (!quoted && (c == ',' || c == '\r' || c == '\n'))
                {
                    fields.Add(cell.ToString());
                    cell.Clear();
                    if (c != ',')
                    {
                        if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                            i++;
                        if (fields.Any(a => a.Length > 0))
                            yield return fields.ToArray();
                        fields.Clear();
                    }
                }
                else
                    cell.Append(c);
            }

            if (quoted)
                throw new FormatException("CSV 引号未闭合");
            if (fields.Count > 0 || cell.Length > 0)
            {
                fields.Add(cell.ToString());
                yield return fields.ToArray();
            }
        }

        public static Catalog Parse(string data, bool json)
        {
            var output = new Catalog();
            var records = new List<Dictionary<string, object>>();
            if (json)
            {
                var ser = new JavaScriptSerializer
                {
                    MaxJsonLength = 8388608,
                    RecursionLimit = 20
                };
                var sets = ser.Deserialize<List<Dictionary<string, object>>>(data);
                foreach (var row in sets)
                    if (row != null)
                        records.Add(new Dictionary<string, object>(row, StringComparer.OrdinalIgnoreCase));
            }
            else
            {
                string[] head = null;
                foreach (var cells in Csv(data))
                {
                    if (head == null)
                    {
                        head = cells.Select(x => x.Trim().TrimStart('\uFEFF')).ToArray();
                        continue;
                    }

                    var rec = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    for (int j = 0; j < head.Length && j < cells.Length; j++)
                        rec[head[j]] = cells[j];
                    records.Add(rec);
                }
            }

            foreach (var rec in records)
            {
                output.Stats.Raw++;
                Func<string, string> get = keys => keys.Split('|').Where(k => rec.ContainsKey(k)).Select(k => Convert.ToString(rec[k]).Trim()).FirstOrDefault(x => x != "") ?? "";
                var t = new Target
                {
                    Id = get("group_id|uin|群号"),
                    External = get("uid"),
                    Name = get("name|group_name|群名|群名称"),
                    Section = get("section|分组"),
                    Source = "本地导入",
                    Hidden = Regex.IsMatch(get("hidden|隐藏"), "^(1|true|是)$", RegexOptions.IgnoreCase)
                };
                if (t.Id != "" && !Target.Valid(t.Id))
                {
                    output.Stats.Issue("导入群号无效");
                    continue;
                }

                if (t.Id == "" && t.External.StartsWith("g:") && Target.Valid(t.External.Substring(2)))
                    t.Id = t.External.Substring(2);
                if (t.Name == "" && t.Id != "")
                    t.Name = "群 " + t.Id;
                output.Merge(t);
            }

            output.Mark();
            return output;
        }
    }
}
