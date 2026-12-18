using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Automation;
using System.Runtime.InteropServices;

namespace QingJian
{
    public sealed class Batch
    {
        public int Ok, Failed, Skipped, Uncertain;
        public string FirstIssue = "";
        public Action<Target, string, string, int> Changed = delegate
        {
        };
        public static string Reason(Exception e)
        {
            if (e is EditorIssue)
                return e.Message;
            if (e is ElementNotAvailableException)
                return "控件在读取时失效";
            if (e is COMException)
                return "QQ 界面接口暂不可用";
            string m = e.Message;
            if (m.Contains("原 QQ 窗口"))
                return "原 QQ 窗口已关闭或隐藏，请重新打开并采集";
            if (m.Contains("切到后台"))
                return "QQ 已失去前台或出现弹窗";
            if (m.Contains("接收文字"))
                return "文字粘贴后输入框仍为空";
            if (m.Contains("图片没有进入"))
                return "图片粘贴后输入框仍为空";
            foreach (string word in new[]
            {
                "群号",
                "群资料",
                "路径",
                "群行",
                "分组",
                "标题",
                "输入框",
                "草稿",
                "剪贴板",
                "焦点",
                "鼠标",
                "遮挡",
                "窗口",
                "前台",
                "后台",
                "按钮",
                "会话",
                "失效",
                "控件",
                "禁言",
                "图片",
                "未稳定",
                "定位",
                "中断"
            }

            )
            {
                if (m.Contains(word))
                    return word + "校验未通过";
            }

            return "目标暂不可达";
        }

        void Issue(Bridge b, Target g, Exception ex, int done)
        {
            string state, detail;
            bool cancel = ex is OperationCanceledException;
            if (b.PendingResult)
            {
                Uncertain++;
                state = "待核实";
                detail = b.Step == SendStep.Submit ? "已尝试调用发送按钮，结果未确认。请先核对聊天记录，勿重复发送" : "已进入手动确认，未确认是否发送。请先核对聊天记录和草稿";
                if (!cancel)
                    detail += " · " + Reason(ex);
            }
            else
            {
                if (cancel)
                {
                    Skipped++;
                    state = "跳过";
                }
                else
                {
                    Failed++;
                    state = "失败";
                }

                detail = (b.PasteStarted ? "已尝试粘贴，尚未点击发送" : "尚未粘贴") + " · " + (cancel ? "任务中止" : Reason(ex));
            }

            if (FirstIssue == "")
                FirstIssue = g.Name + " · " + detail;
            Changed(g, state, detail, done);
        }

        public void Run(Bridge b, List<Target> source, bool dry, int delay, Action<Target> perform)
        {
            var queue = source.GroupBy(x => x.Uid).Select(g => g.First()).ToList();
            for (int i = 0; i < queue.Count; i++)
            {
                b.Check();
                b.ResetAttempt();
                var g = queue[i];
                if (!g.Live || g.PathKey == "")
                {
                    Skipped++;
                    Changed(g, "跳过", "未关联本轮 QQ 群路径", i + 1);
                    continue;
                }

                Changed(g, dry ? "试跑中" : "发送中", "", i);
                try
                {
                    perform(g);
                    Ok++;
                    Changed(g, dry ? "试跑通过" : "成功", dry ? "已核对群资料和输入框" : "请在 QQ 核实送达", i + 1);
                }
                catch (OperationCanceledException ex)
                {
                    Issue(b, g, ex, i);
                    throw;
                }
                catch (Exception ex)
                {
                    Issue(b, g, ex, i + 1);
                }

                if (i + 1 < queue.Count)
                {
                    b.Status("等待下一群");
                    b.Sleep(delay);
                }
            }
        }
    }
}
