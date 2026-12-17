using System;
using System.Drawing;
using System.Windows.Forms;

namespace DesktopBar
{
    public class SettingsForm : Form
    {
        private readonly BarConfig _working;
        private readonly Action<BarConfig> _applyCallback;

        private NumericUpDown _numIconSize;
        private NumericUpDown _numMarginX;
        private NumericUpDown _numMarginY;
        private CheckBox _chkAutoHide;
        private NumericUpDown _numShowDelay;
        private NumericUpDown _numHideDelay;
        private NumericUpDown _numLeftGap;
        private NumericUpDown _numRightGap;
        private CheckBox _chkDisableFullscreen;
        private NumericUpDown _numBgOpacity;
        private CheckBox _chkShowLabels;
        private CheckBox _chkTooltips;
        private CheckBox _chkSortAlpha;
        private Font _customFont;

        public SettingsForm(BarConfig current, Action<BarConfig> applyCallback)
        {
            _working = current.Clone();
            _applyCallback = applyCallback;
            BuildUi();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _customFont != null)
            {
                _customFont.Dispose();
                _customFont = null;
            }
            base.Dispose(disposing);
        }

        private void BuildUi()
        {
            Text = "DesktopBar 设置（多显示器自动同步）";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = true;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            _customFont = new Font("Microsoft YaHei UI", 9.5f);
            Font = _customFont;
            ClientSize = new Size(410, 445);

            int y = 16;
            _numIconSize = AddNumericRow("图标大小 (24-72 px):", 24, 72, _working.IconSize, ref y);
            _numMarginX = AddNumericRow("水平边距 (2-24 px):", 2, 24, _working.MarginX, ref y);
            _numMarginY = AddNumericRow("垂直边距 (2-24 px):", 2, 24, _working.MarginY, ref y);
            _chkAutoHide = AddCheckRow("自动隐藏顶部工具栏", _working.AutoHide, ref y);
            _numShowDelay = AddNumericRow("弹出延迟 (0-2000 ms):", 0, 2000, _working.AutoShowDelayMs, ref y, 50);
            _numHideDelay = AddNumericRow("移开收起延迟 (100-3000 ms):", 100, 3000, _working.AutoHideDelayMs, ref y, 50);
            _numLeftGap = AddNumericRow("左上角防误触宽度 (px):", 0, 500, _working.CornerLeftGap, ref y, 20);
            _numRightGap = AddNumericRow("右上角关闭按钮防误触宽度 (px):", 0, 500, _working.CornerRightGap, ref y, 20);
            _chkDisableFullscreen = AddCheckRow("全屏应用（F11/视频/游戏）禁用弹出", _working.DisableInFullscreen, ref y);
            _numBgOpacity = AddNumericRow("底色不透明度 (0%=全透明跟随壁纸):", 0, 100, (int)Math.Round(_working.BackgroundOpacity * 100), ref y, 5);
            _chkShowLabels = AddCheckRow("图标下方显示文件名称", _working.ShowLabels, ref y);
            _chkTooltips = AddCheckRow("悬停显示文件详细信息卡片", _working.ShowTooltips, ref y);
            _chkSortAlpha = AddCheckRow("按名称自动排序（取消则支持拖拽排序）", _working.SortAlphabetically, ref y);

            Button btnOk = new Button();
            btnOk.Text = "确定";
            btnOk.SetBounds(130, y + 8, 78, 30);
            btnOk.Click += delegate { PushChanges(); Close(); };

            Button btnApply = new Button();
            btnApply.Text = "应用";
            btnApply.SetBounds(218, y + 8, 78, 30);
            btnApply.Click += delegate { PushChanges(); };

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.SetBounds(306, y + 8, 78, 30);
            btnCancel.Click += delegate { Close(); };

            Controls.AddRange(new Control[] { btnOk, btnApply, btnCancel });
            AcceptButton = btnOk;
            CancelButton = btnCancel;
        }

        private NumericUpDown AddNumericRow(string label, int min, int max, int val, ref int y, int inc = 1)
        {
            Label lbl = new Label();
            lbl.Text = label;
            lbl.SetBounds(16, y + 3, 250, 22);
            NumericUpDown num = new NumericUpDown();
            num.Minimum = min;
            num.Maximum = max;
            num.Increment = inc;
            num.Value = Math.Max(min, Math.Min(max, val));
            num.SetBounds(284, y, 100, 24);
            Controls.Add(lbl);
            Controls.Add(num);
            y += 30;
            return num;
        }

        private CheckBox AddCheckRow(string label, bool checkedVal, ref int y)
        {
            CheckBox chk = new CheckBox();
            chk.Text = label;
            chk.Checked = checkedVal;
            chk.SetBounds(16, y, 368, 24);
            Controls.Add(chk);
            y += 28;
            return chk;
        }

        private void PushChanges()
        {
            _working.IconSize = (int)_numIconSize.Value;
            _working.MarginX = (int)_numMarginX.Value;
            _working.MarginY = (int)_numMarginY.Value;
            _working.AutoHide = _chkAutoHide.Checked;
            _working.AutoShowDelayMs = (int)_numShowDelay.Value;
            _working.AutoHideDelayMs = (int)_numHideDelay.Value;
            _working.CornerLeftGap = (int)_numLeftGap.Value;
            _working.CornerRightGap = (int)_numRightGap.Value;
            _working.DisableInFullscreen = _chkDisableFullscreen.Checked;
            _working.BackgroundOpacity = ((double)_numBgOpacity.Value) / 100.0;
            _working.ShowLabels = _chkShowLabels.Checked;
            _working.ShowTooltips = _chkTooltips.Checked;
            _working.SortAlphabetically = _chkSortAlpha.Checked;
            _working.Clamp();
            _applyCallback(_working.Clone());
        }
    }
}
