using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DesktopBar
{
    public class BarConfig
    {
        public int IconSize { get; set; }
        public int MarginX { get; set; }
        public int MarginY { get; set; }
        public bool AutoHide { get; set; }
        public int AutoShowDelayMs { get; set; }
        public int AutoHideDelayMs { get; set; }
        public int CornerLeftGap { get; set; }
        public int CornerRightGap { get; set; }
        public bool DisableInFullscreen { get; set; }
        public double BackgroundOpacity { get; set; }
        public bool ShowTooltips { get; set; }
        public bool ShowLabels { get; set; }
        public bool SortAlphabetically { get; set; }
        public List<string> CustomOrder { get; set; }

        public BarConfig()
        {
            IconSize = 39;
            MarginX = 9;
            MarginY = 9;
            AutoHide = true;
            AutoShowDelayMs = 250;
            AutoHideDelayMs = 350;
            CornerLeftGap = 120;
            CornerRightGap = 240;
            DisableInFullscreen = true;
            BackgroundOpacity = 0.0;
            ShowTooltips = true;
            ShowLabels = true;
            SortAlphabetically = false;
            CustomOrder = new List<string>();
        }

        public BarConfig Clone()
        {
            BarConfig copy = new BarConfig();
            copy.IconSize = IconSize;
            copy.MarginX = MarginX;
            copy.MarginY = MarginY;
            copy.AutoHide = AutoHide;
            copy.AutoShowDelayMs = AutoShowDelayMs;
            copy.AutoHideDelayMs = AutoHideDelayMs;
            copy.CornerLeftGap = CornerLeftGap;
            copy.CornerRightGap = CornerRightGap;
            copy.DisableInFullscreen = DisableInFullscreen;
            copy.BackgroundOpacity = BackgroundOpacity;
            copy.ShowTooltips = ShowTooltips;
            copy.ShowLabels = ShowLabels;
            copy.SortAlphabetically = SortAlphabetically;
            copy.CustomOrder = CustomOrder != null ? new List<string>(CustomOrder) : new List<string>();
            return copy;
        }

        public void Clamp()
        {
            IconSize = Math.Max(24, Math.Min(72, IconSize));
            MarginX = Math.Max(2, Math.Min(24, MarginX));
            MarginY = Math.Max(2, Math.Min(24, MarginY));
            AutoShowDelayMs = Math.Max(0, Math.Min(2000, AutoShowDelayMs));
            AutoHideDelayMs = Math.Max(100, Math.Min(3000, AutoHideDelayMs));
            CornerLeftGap = Math.Max(0, Math.Min(500, CornerLeftGap));
            CornerRightGap = Math.Max(0, Math.Min(500, CornerRightGap));
            BackgroundOpacity = Math.Max(0.0, Math.Min(1.0, BackgroundOpacity));
            if (CustomOrder == null)
            {
                CustomOrder = new List<string>();
            }
        }

        public static BarConfig Load(string path)
        {
            BarConfig cfg = new BarConfig();
            if (!File.Exists(path))
            {
                cfg.Clamp();
                return cfg;
            }
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                BarConfig loaded = ser.Deserialize<BarConfig>(json);
                if (loaded != null)
                {
                    loaded.Clamp();
                    return loaded;
                }
            }
            catch
            {
                try
                {
                    string bak = path + ".corrupt." + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    File.Copy(path, bak, true);
                }
                catch { }
            }
            cfg.Clamp();
            return cfg;
        }

        public void Save(string path)
        {
            Clamp();
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            JavaScriptSerializer ser = new JavaScriptSerializer();
            string json = ser.Serialize(this);
            string tmp = path + ".tmp." + Guid.NewGuid().ToString("N");
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    try
                    {
                        if (File.Exists(path))
                        {
                            File.Replace(tmp, path, null, true);
                        }
                        else
                        {
                            File.Move(tmp, path);
                        }
                        return;
                    }
                    catch (IOException)
                    {
                        if (i == 5) throw;
                        Thread.Sleep(40 * (i + 1));
                    }
                    catch (UnauthorizedAccessException)
                    {
                        if (i == 5) throw;
                        Thread.Sleep(40 * (i + 1));
                    }
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
                catch { }
            }
        }
    }
}
