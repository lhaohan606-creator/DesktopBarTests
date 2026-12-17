using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace DesktopBar
{
    public static class DesktopBarTests
    {
        private static int _passed;
        private static int _failed;

        private static void AssertTrue(bool cond, string name)
        {
            if (cond)
            {
                _passed++;
                Console.WriteLine("PASS: " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + name);
            }
        }

        [STAThread]
        public static int Main()
        {
            TestBarConfigRoundTrip();
            TestDesktopModelFilterAndOrder();
            TestFileOpsMoveCollisionCycleAndRecycleGuard();
            TestShellInteropIconAndDataObject();
            TestSettingsFormConstruction();
            TestMultiMonitorGeometry();
            TestHoverDetailsAndUiEffects();
            Console.WriteLine(string.Format("Summary: {0} passed, {1} failed", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void TestBarConfigRoundTrip()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "DesktopBarTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string cfgPath = Path.Combine(tmp, "settings.json");
                BarConfig def = new BarConfig();
                AssertTrue(def.BackgroundOpacity == 0.0, "BarConfig defaults to 0% wallpaper-following background");
                AssertTrue(def.ShowLabels, "BarConfig defaults to ShowLabels=true");

                string legacyPath = Path.Combine(tmp, "legacy.json");
                File.WriteAllText(legacyPath, "{\"IconSize\":40,\"AutoHide\":true,\"ShowTooltips\":true}");
                BarConfig legacyLoaded = BarConfig.Load(legacyPath);
                AssertTrue(legacyLoaded.ShowLabels, "BarConfig backward-compatible load keeps ShowLabels=true");

                BarConfig cfg = new BarConfig();
                cfg.IconSize = 48;
                cfg.CornerRightGap = 260;
                cfg.BackgroundOpacity = 0.25;
                cfg.ShowLabels = false;
                cfg.CustomOrder = new List<string> { "工作", "b.docx" };
                cfg.Save(cfgPath);

                BarConfig loaded = BarConfig.Load(cfgPath);
                AssertTrue(loaded.IconSize == 48 && loaded.CornerRightGap == 260 && Math.Abs(loaded.BackgroundOpacity - 0.25) < 0.001 && !loaded.ShowLabels, "BarConfig round-trip values");
                AssertTrue(loaded.CustomOrder.Count == 2 && loaded.CustomOrder[0] == "工作", "BarConfig custom order preserved");
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private static void TestDesktopModelFilterAndOrder()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "DesktopBarModel_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                Directory.CreateDirectory(Path.Combine(tmp, "工作"));
                File.WriteAllText(Path.Combine(tmp, "报告.docx"), "doc");
                File.WriteAllText(Path.Combine(tmp, "工具.lnk"), "lnk");
                File.WriteAllText(Path.Combine(tmp, "desktop.ini"), "ini");
                File.WriteAllText(Path.Combine(tmp, "~$报告.docx"), "tmp");
                File.WriteAllText(Path.Combine(tmp, "~WRL0001.tmp"), "wrl");
                string hidden = Path.Combine(tmp, "secret.txt");
                File.WriteAllText(hidden, "hid");
                File.SetAttributes(hidden, FileAttributes.Hidden);

                BarConfig cfg = new BarConfig();
                cfg.CustomOrder = new List<string> { "报告.docx", "工作" };
                List<DesktopEntry> entries = DesktopModel.ScanAndOrder(tmp, cfg);

                AssertTrue(entries.Count == 3, "DesktopModel filters desktop.ini/~$/hidden/tmp");
                AssertTrue(entries[0].Name == "报告.docx" && entries[1].Name == "工作" && entries[2].Name == "工具.lnk", "DesktopModel preserves custom order & appends new");
                AssertTrue(entries[2].DisplayName == "工具" && entries[2].IsShortcut, "DesktopModel strips .lnk for DisplayName");
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private static void TestFileOpsMoveCollisionCycleAndRecycleGuard()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "DesktopBarOps_" + Guid.NewGuid().ToString("N"));
            string desk = Path.Combine(tmp, "Desktop");
            string outside = Path.Combine(tmp, "Outside");
            Directory.CreateDirectory(desk);
            Directory.CreateDirectory(outside);
            try
            {
                string work = Path.Combine(desk, "工作");
                string sub = Path.Combine(desk, "草稿");
                Directory.CreateDirectory(work);
                Directory.CreateDirectory(sub);

                string pdf = Path.Combine(desk, "讲义.pdf");
                string docx = Path.Combine(desk, "方案.docx");
                File.WriteAllText(pdf, "PDF1");
                File.WriteAllText(docx, "DOCX");
                File.WriteAllText(Path.Combine(work, "讲义.pdf"), "EXISTING");

                string err;
                AssertTrue(FileOps.MoveToFolder(pdf, work, out err), "Move PDF with collision succeeds");
                AssertTrue(!File.Exists(pdf) && File.Exists(Path.Combine(work, "讲义 (2).pdf")), "Collision creates (2) copy safely");
                AssertTrue(File.ReadAllText(Path.Combine(work, "讲义.pdf")) == "EXISTING", "Existing file not overwritten");

                AssertTrue(FileOps.MoveToFolder(docx, work, out err) && File.Exists(Path.Combine(work, "方案.docx")), "Move Word docx into folder");
                AssertTrue(FileOps.MoveToFolder(sub, work, out err) && Directory.Exists(Path.Combine(work, "草稿")), "Move subfolder into folder");
                AssertTrue(!FileOps.MoveToFolder(work, work, out err), "Cycle guard prevents moving folder into itself");

                Directory.CreateDirectory(Path.Combine(desk, "Project.v1.2"));
                string dupDir = Path.Combine(work, "Project.v1.2");
                Directory.CreateDirectory(dupDir);
                AssertTrue(FileOps.MoveToFolder(Path.Combine(desk, "Project.v1.2"), work, out err) && Directory.Exists(Path.Combine(work, "Project.v1.2 (2)")), "Directory collision keeps dots intact");

                string renamed;
                AssertTrue(FileOps.RenameItem(Path.Combine(work, "方案.docx"), "新方案.docx", out renamed), "RenameItem succeeds");
                AssertTrue(File.Exists(Path.Combine(work, "新方案.docx")), "Renamed file exists");
                AssertTrue(FileOps.RenameItem(Path.Combine(work, "Project.v1.2"), "project.v1.2", out renamed), "Case-only directory rename succeeds");

                string outFile = Path.Combine(outside, "keep.txt");
                File.WriteAllText(outFile, "keep");
                string recErr;
                AssertTrue(!FileOps.MoveToRecycleBin(outFile, desk, out recErr) && File.Exists(outFile), "Recycle guard rejects outside path");
                AssertTrue(!FileOps.MoveToRecycleBin(desk, desk, out recErr), "Recycle guard rejects root itself");
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private static void TestShellInteropIconAndDataObject()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "DesktopBarShell_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string doc = Path.Combine(tmp, "DAMPE_悟空暗物质卫星综述.docx");
                File.WriteAllText(doc, "DOCX");

                using (Bitmap bmp = ShellInterop.GetCrispIconBitmap(doc, 40))
                {
                    AssertTrue(bmp != null && bmp.Width > 0 && bmp.Height > 0, "GetCrispIconBitmap returns valid icon");
                }

                IntPtr dataObj;
                IntPtr[] pidls;
                bool ok = ShellInterop.CreateShellDataObject(new string[] { doc }, out dataObj, out pidls);
                AssertTrue(ok && dataObj != IntPtr.Zero && pidls.Length == 1, "CreateShellDataObject succeeds for Chinese .docx");
                ShellInterop.ReleaseComPointer(dataObj);
                foreach (IntPtr p in pidls)
                {
                    if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p);
                }
            }
            finally
            {
                Directory.Delete(tmp, true);
            }
        }

        private static void TestSettingsFormConstruction()
        {
            BarConfig cfg = new BarConfig();
            using (SettingsForm form = new SettingsForm(cfg, delegate { }))
            {
                AssertTrue(form.Text.Contains("DesktopBar"), "SettingsForm builds cleanly");
            }
        }

        private static void TestMultiMonitorGeometry()
        {
            BarConfig cfg = new BarConfig();
            Rectangle d5 = new Rectangle(0, 0, 2560, 1440);
            Rectangle d1 = new Rectangle(2560, -168, 2560, 1600);

            Rectangle s5 = BarForm.ComputeTriggerStripRect(d5, cfg, 1.25f);
            Rectangle h5 = BarForm.ComputeTriggerHoverRect(d5, cfg, 1.25f);
            Rectangle e5 = BarForm.ComputeExpandedRect(d5, cfg, 1.25f, 3);

            AssertTrue(s5.Y == 0 && s5.Height == 2 && h5.Y == 0 && h5.Height >= 6, "DISPLAY5 trigger rects sit at Y=0");
            AssertTrue(h5.Contains(new Point(1280, 0)) && h5.Contains(new Point(1280, 5)), "DISPLAY5 hover contains top-center");
            AssertTrue(!h5.Contains(new Point(50, 0)) && !h5.Contains(new Point(2500, 0)), "DISPLAY5 hover excludes corner gaps");
            AssertTrue(e5.Y == 0 && e5.Left > d5.Left && e5.Right < d5.Right, "DISPLAY5 expanded rect centered at Y=0");

            Rectangle s1 = BarForm.ComputeTriggerStripRect(d1, cfg, 1.50f);
            Rectangle h1 = BarForm.ComputeTriggerHoverRect(d1, cfg, 1.50f);
            Rectangle e1 = BarForm.ComputeExpandedRect(d1, cfg, 1.50f, 3);

            AssertTrue(s1.Y == -168 && s1.Height == 2 && h1.Y == -168 && h1.Height >= 6, "DISPLAY1 trigger rects sit at Y=-168");
            AssertTrue(h1.Contains(new Point(3840, -168)) && h1.Contains(new Point(3840, -162)), "DISPLAY1 hover contains top-center");
            AssertTrue(!h1.Contains(new Point(1280, 0)) && !h1.Contains(new Point(2600, -168)) && !h1.Contains(new Point(5050, -168)), "DISPLAY1 hover excludes DISPLAY5 and corner gaps");
            AssertTrue(e1.Y == -168 && e1.Left > d1.Left && e1.Right < d1.Right, "DISPLAY1 expanded rect centered at Y=-168");

            AssertTrue(!h5.IntersectsWith(d1) && !e5.IntersectsWith(d1), "DISPLAY5 rects do not intersect DISPLAY1");
            AssertTrue(!h1.IntersectsWith(d5) && !e1.IntersectsWith(d5), "DISPLAY1 rects do not intersect DISPLAY5");

            AssertTrue(BarForm.ShouldKeepExpanded(new Point(500, 2), e5, h5), "DISPLAY5 keeps expanded on top edge outside icons");
            AssertTrue(BarForm.ShouldKeepExpanded(new Point(1280, 30), e5, h5), "DISPLAY5 keeps expanded over icons");
            AssertTrue(!BarForm.ShouldKeepExpanded(new Point(500, 50), e5, h5), "DISPLAY5 collapses below top edge outside icons");
            AssertTrue(BarForm.ShouldKeepExpanded(new Point(3000, -165), e1, h1), "DISPLAY1 keeps expanded on top edge outside icons");
            AssertTrue(!BarForm.ShouldKeepExpanded(new Point(3000, -100), e1, h1), "DISPLAY1 collapses below top edge outside icons");
        }

        private static void TestHoverDetailsAndUiEffects()
        {
            AssertTrue(DesktopModel.FormatFileSize(512) == "512 B", "FormatFileSize handles bytes");
            AssertTrue(DesktopModel.FormatFileSize(2048) == "2.0 KB", "FormatFileSize handles KB");
            AssertTrue(DesktopModel.FormatFileSize(5L * 1024 * 1024) == "5.0 MB", "FormatFileSize handles MB");
            AssertTrue(DesktopModel.FormatFileSize(2L * 1024 * 1024 * 1024) == "2.00 GB", "FormatFileSize handles GB");

            DesktopEntry pdfEntry = new DesktopEntry();
            pdfEntry.Name = "paper.pdf";
            pdfEntry.DisplayName = "paper.pdf";
            pdfEntry.Extension = ".pdf";
            AssertTrue(DesktopModel.GetFriendlyTypeName(pdfEntry) == "PDF 文档", "Friendly type identifies PDF");

            string tmp = Path.Combine(Path.GetTempPath(), "DesktopBarHover_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string folderPath = Path.Combine(tmp, "工作");
                Directory.CreateDirectory(folderPath);
                File.WriteAllText(Path.Combine(folderPath, "a.txt"), "A");
                File.WriteAllText(Path.Combine(folderPath, "b.txt"), "B");
                string docPath = Path.Combine(tmp, "综述.docx");
                File.WriteAllText(docPath, "1234567890");

                List<DesktopEntry> entries = DesktopModel.ScanAndOrder(tmp, new BarConfig());
                AssertTrue(entries.Count == 2, "ScanAndOrder finds temp folder and docx");
                HoverDetailInfo folderInfo = DesktopModel.BuildHoverDetails(entries[0]);
                HoverDetailInfo docInfo = DesktopModel.BuildHoverDetails(entries[1]);
                AssertTrue(folderInfo.Title == "工作" && folderInfo.SummaryLine.Contains("含 2 项"), "BuildHoverDetails counts folder items");
                AssertTrue(docInfo.Title == "综述.docx" && docInfo.SummaryLine.Contains("Word 文档") && docInfo.SummaryLine.Contains("10 B") && docInfo.ModifiedLine.StartsWith("修改时间："), "BuildHoverDetails populates file summary & modified time");
            }
            finally
            {
                Directory.Delete(tmp, true);
            }

            AssertTrue(Math.Abs(UiEffects.EaseOutCubic(0f)) < 0.0001f && UiEffects.EaseOutCubic(0.5f) > 0.5f && Math.Abs(UiEffects.EaseOutCubic(1f) - 1f) < 0.0001f, "EaseOutCubic curve behaves cleanly");
            using (System.Drawing.Drawing2D.GraphicsPath gp = UiEffects.CreateRoundedRect(new RectangleF(0f, 0f, 120f, 40f), 12f))
            {
                AssertTrue(gp.PointCount > 4, "CreateRoundedRect builds curved geometry");
            }

            BarConfig withLabels = new BarConfig();
            BarConfig noLabels = new BarConfig();
            noLabels.ShowLabels = false;
            Size szWith = BarForm.ComputeSlotSize(withLabels, 1.25f);
            Size szNo = BarForm.ComputeSlotSize(noLabels, 1.25f);
            AssertTrue(szWith.Height > szNo.Height && szWith.Width >= szNo.Width, "ShowLabels expands slot height for label");

            Rectangle d5 = new Rectangle(0, 0, 2560, 1440);
            Rectangle d1 = new Rectangle(2560, -168, 2560, 1600);
            Rectangle cardLeft = HoverCardForm.ComputeCardRect(new Rectangle(2, 0, 70, 70), d5, new Size(220, 76), 1.25f);
            Rectangle cardRight = HoverCardForm.ComputeCardRect(new Rectangle(5080, -168, 70, 70), d1, new Size(220, 76), 1.50f);
            AssertTrue(cardLeft.Left >= d5.Left && cardLeft.Top > 0, "HoverCard clamps inside DISPLAY5 left edge");
            AssertTrue(cardRight.Right <= d1.Right && cardRight.Top > d1.Top, "HoverCard clamps inside DISPLAY1 negative-Y right edge");
        }
    }
}
