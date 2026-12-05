using System;
using System.Drawing;
using System.Windows.Forms;

class DeskWindow : Form
{
    internal static bool Motion = SystemInformation.IsMenuAnimationEnabled;
    static readonly Color Ink = Color.FromArgb(31, 53, 71);
    static readonly Color Paper = Color.FromArgb(241, 245, 247);
    public DeskWindow()
    {
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = Paper;
        ForeColor = Ink;
    }
    protected override void OnLoad(EventArgs e)
    {
        StyleControls(this);
        base.OnLoad(e);
    }
    static void StyleControls(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            var button = control as Button;
            if (button != null)
            {
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderColor = Color.FromArgb(158, 178, 190);
                button.BackColor = Color.White;
                button.Margin = new Padding(4, 3, 4, 3);
            }
            StyleControls(control);
        }
    }
    protected static void Pulse(Control control)
    {
        if (!Motion || control.IsDisposed) return;
        var old = control.BackColor;
        var tint = Color.FromArgb(207, 232, 238);
        if (old == tint) return;
        control.BackColor = tint;
        var timer = new Timer { Interval = 180 };
        timer.Tick += delegate {
            timer.Dispose();
            if (!control.IsDisposed) control.BackColor = old;
        };
        timer.Start();
    }
}
