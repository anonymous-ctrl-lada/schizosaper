using System.Drawing;
using Oversaper.Core.Model;

namespace Oversaper.View;

/// <summary>Простой диалог в стиле Windows 98: запрос зерна для новой игры.</summary>
internal sealed class PromptForm : Form
{
    private readonly TextBox _box = new();

    public string Value => _box.Text;

    public PromptForm(string title, string label)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        ClientSize = new Size(360, 118);
        BackColor = Win98.Bg;
        Font = Win98.Font(8.25f);

        Controls.Add(new Label { Text = label, AutoSize = true, Location = new Point(12, 14) });
        _box.SetBounds(12, 38, 336, 23);
        Controls.Add(_box);

        var ok = new Button { Text = "ОК", DialogResult = DialogResult.OK, Size = new Size(80, 26), Location = new Point(172, 76) };
        var cancel = new Button { Text = "Отмена", DialogResult = DialogResult.Cancel, Size = new Size(80, 26), Location = new Point(262, 76) };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;
    }
}
