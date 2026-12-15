// Settings window: output, headphone/DAC options and the 10-band graphic EQ.
// Every control writes straight to the card; values are read back from the card when the window opens.

using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using OpenAE5.Com;

namespace OpenAE5
{
    class SettingsForm : Form
    {
        static readonly string[] BandNames = { "31 Hz", "62 Hz", "125 Hz", "250 Hz", "500 Hz", "1 kHz", "2 kHz", "4 kHz", "8 kHz", "16 kHz" };

        public event Action OutputChanged;

        bool loading;
        readonly Label status = new Label();
        readonly RadioButton rbSpeakers = new RadioButton();
        readonly RadioButton rbHeadphones = new RadioButton();
        readonly ComboBox cbLineOut = new ComboBox();
        readonly ComboBox cbLoad = new ComboBox();
        readonly ComboBox cbDac = new ComboBox();
        readonly CheckBox cbEqOn = new CheckBox();
        readonly TrackBar tbPreamp = new TrackBar();
        readonly Label lblPreamp = new Label();
        readonly TrackBar[] tbBands = new TrackBar[EqParam.BandCount];
        readonly Label[] lblBands = new Label[EqParam.BandCount];

        public SettingsForm()
        {
            Text = "OpenAE5 settings";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            ClientSize = new Size(460, 500);
            Font = new Font("Segoe UI", 9f);

            TabControl tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.TabPages.Add(BuildOutputTab());
            tabs.TabPages.Add(BuildEqTab());
            Controls.Add(tabs);

            status.Dock = DockStyle.Bottom;
            status.Height = 22;
            status.Padding = new Padding(6, 3, 0, 0);
            Controls.Add(status);

            Shown += delegate { LoadFromCard(); };
        }

        // ---------------- Output / headphones ----------------
        TabPage BuildOutputTab()
        {
            TabPage page = new TabPage("Output");
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 2;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Padding = new Padding(10);

            rbSpeakers.Text = "Speakers";
            rbHeadphones.Text = "Headphones";
            FlowLayoutPanel outPanel = new FlowLayoutPanel();
            outPanel.AutoSize = true;
            outPanel.Controls.Add(rbSpeakers);
            outPanel.Controls.Add(rbHeadphones);
            rbSpeakers.CheckedChanged += delegate { if (rbSpeakers.Checked) WriteOutput(Card.Speakers); };
            rbHeadphones.CheckedChanged += delegate { if (rbHeadphones.Checked) WriteOutput(Card.Headphones); };

            cbLineOut.DropDownStyle = ComboBoxStyle.DropDownList;
            cbLineOut.Items.AddRange(new object[] { "Multichannel", "Stereo / dual headphones", "Multichannel, pseudo 7.1" });
            cbLineOut.SelectedIndexChanged += delegate { WriteCombo(cbLineOut, DevParam.LineOutConfig, "Line-out mode"); };

            cbLoad.DropDownStyle = ComboBoxStyle.DropDownList;
            for (int i = 0; i <= 4; i++) cbLoad.Items.Add("Setting " + i);
            cbLoad.SelectedIndexChanged += delegate { WriteCombo(cbLoad, DevParam.HpLoadSelect, "Headphone load"); };

            cbDac.DropDownStyle = ComboBoxStyle.DropDownList;
            for (int i = 0; i <= 10; i++) cbDac.Items.Add("Filter " + i);
            cbDac.SelectedIndexChanged += delegate { WriteCombo(cbDac, DevParam.DacFilterTypeSelect, "DAC filter"); };

            AddRow(t, "Output", outPanel);
            AddRow(t, "Line-out mode", cbLineOut);
            AddRow(t, "Headphone load (raw 0-4)", cbLoad);
            AddRow(t, "DAC filter (raw 0-10)", cbDac);

            Label note = new Label();
            note.Text = "The load and filter entries are the card's raw values. Their names in Sound Blaster Command "
                      + "have not been mapped yet - compare to see which value is which.";
            note.AutoSize = false;
            note.Height = 60;
            note.Dock = DockStyle.Fill;
            note.ForeColor = SystemColors.GrayText;
            t.Controls.Add(note, 0, t.RowCount);
            t.SetColumnSpan(note, 2);

            page.Controls.Add(t);
            return page;
        }

        static void AddRow(TableLayoutPanel t, string label, Control c)
        {
            int r = t.RowCount;
            t.RowCount = r + 1;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            Label l = new Label();
            l.Text = label;
            l.AutoSize = false;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            c.Dock = c is ComboBox ? DockStyle.Fill : DockStyle.None;
            t.Controls.Add(l, 0, r);
            t.Controls.Add(c, 1, r);
        }

        // ---------------- Equalizer ----------------
        TabPage BuildEqTab()
        {
            TabPage page = new TabPage("Equalizer");
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 3;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            t.Padding = new Padding(8);

            cbEqOn.Text = "Enable equalizer";
            cbEqOn.AutoSize = true;
            cbEqOn.CheckedChanged += delegate
            {
                if (loading) return;
                try { Card.SetBool(Feature.GraphicEq, EqParam.Enable, cbEqOn.Checked); Say("EQ " + (cbEqOn.Checked ? "on" : "off")); }
                catch (Exception ex) { Say("EQ enable failed: " + ex.Message); }
            };
            t.Controls.Add(cbEqOn, 0, 0);
            t.SetColumnSpan(cbEqOn, 3);

            tbPreamp.Minimum = -24; tbPreamp.Maximum = 24; tbPreamp.TickFrequency = 4; // 0.5 dB steps, +-12 dB
            AddSlider(t, 1, "Preamp", tbPreamp, lblPreamp, EqParam.Preamp);
            for (int i = 0; i < EqParam.BandCount; i++)
            {
                tbBands[i] = new TrackBar();
                lblBands[i] = new Label();
                tbBands[i].Minimum = -48; tbBands[i].Maximum = 48; tbBands[i].TickFrequency = 8; // 0.5 dB steps, +-24 dB
                AddSlider(t, 2 + i, BandNames[i], tbBands[i], lblBands[i], EqParam.Band0 + (uint)i);
            }

            Button reset = new Button();
            reset.Text = "Reset to flat";
            reset.AutoSize = true;
            reset.Click += delegate { ResetEq(); };
            t.Controls.Add(reset, 1, 2 + EqParam.BandCount);

            page.Controls.Add(t);
            return page;
        }

        void AddSlider(TableLayoutPanel t, int row, string name, TrackBar bar, Label val, uint paramId)
        {
            t.RowCount = Math.Max(t.RowCount, row + 1);
            Label l = new Label();
            l.Text = name;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            bar.Dock = DockStyle.Fill;
            bar.AutoSize = false;
            bar.Height = 32;
            val.Dock = DockStyle.Fill;
            val.TextAlign = ContentAlignment.MiddleRight;
            val.Text = "0.0 dB";
            bar.ValueChanged += delegate
            {
                float db = bar.Value / 2f;
                val.Text = FormatDb(db);
                if (loading) return;
                try { Card.SetFloat(Feature.GraphicEq, paramId, db); }
                catch (Exception ex) { Say("EQ write failed: " + ex.Message); }
            };
            t.Controls.Add(l, 0, row);
            t.Controls.Add(bar, 1, row);
            t.Controls.Add(val, 2, row);
        }

        static string FormatDb(float db)
        {
            return db.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " dB";
        }

        void ResetEq()
        {
            tbPreamp.Value = 0;                                   // each ValueChanged writes to the card
            for (int i = 0; i < EqParam.BandCount; i++) tbBands[i].Value = 0;
            Say("EQ reset to flat");
        }

        // ---------------- load / write ----------------
        void LoadFromCard()
        {
            loading = true;
            try
            {
                uint o = Card.GetOutput();
                rbSpeakers.Checked = (o == Card.Speakers);
                rbHeadphones.Checked = (o != Card.Speakers);
                SelectClamped(cbLineOut, Card.GetDword(Feature.DeviceControl, DevParam.LineOutConfig));
                SelectClamped(cbLoad, Card.GetDword(Feature.DeviceControl, DevParam.HpLoadSelect));
                SelectClamped(cbDac, Card.GetDword(Feature.DeviceControl, DevParam.DacFilterTypeSelect));
                cbEqOn.Checked = Card.GetBool(Feature.GraphicEq, EqParam.Enable);
                SetBar(tbPreamp, Card.GetFloat(Feature.GraphicEq, EqParam.Preamp));
                for (int i = 0; i < EqParam.BandCount; i++)
                    SetBar(tbBands[i], Card.GetFloat(Feature.GraphicEq, EqParam.Band0 + (uint)i));
                Say("Loaded current card settings");
            }
            catch (Exception ex) { Say("Could not read the card: " + ex.Message); }
            finally { loading = false; }
        }

        static void SelectClamped(ComboBox cb, uint v)
        {
            cb.SelectedIndex = (int)Math.Min(v, (uint)(cb.Items.Count - 1));
        }

        static void SetBar(TrackBar bar, float db)
        {
            int v = (int)Math.Round(db * 2f);
            bar.Value = Math.Max(bar.Minimum, Math.Min(bar.Maximum, v));
        }

        void WriteOutput(uint v)
        {
            if (loading) return;
            try { Card.SetOutput(v); Say(v == Card.Speakers ? "Output: speakers" : "Output: headphones"); if (OutputChanged != null) OutputChanged(); }
            catch (Exception ex) { Say("Output switch failed: " + ex.Message); }
        }

        void WriteCombo(ComboBox cb, uint paramId, string what)
        {
            if (loading || cb.SelectedIndex < 0) return;
            try { uint back = Card.SetDword(Feature.DeviceControl, paramId, (uint)cb.SelectedIndex); Say(what + " = " + back); }
            catch (Exception ex) { Say(what + " failed: " + ex.Message); }
        }

        void Say(string s) { status.Text = s; }
    }
}
