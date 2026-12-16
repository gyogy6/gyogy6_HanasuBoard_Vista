using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Xml.Serialization;

[assembly: AssemblyTitle("はなすボード")]
[assembly: AssemblyProduct("はなすボード")]
[assembly: AssemblyCompany("gyogy6")]
[assembly: AssemblyVersion("0.1.1.0")]
[assembly: AssemblyFileVersion("0.1.1.0")]

namespace Gyogy6.HanasuBoard
{
    public delegate void Act();
    public delegate void StrAct(string s);
    public delegate void IntAct(int i);

    public class Entry { public string Id; public long T; public string Who; public string Kind; public string Text; public bool Ink; }
    public class Prefs { public int Size = 1; public string Layout = "single"; public int Days = 0; }
    public class Cat { public string Name; public List<string> Items = new List<string>(); }

    public static class Store
    {
        public static string Dir;
        static readonly byte[] Salt = Encoding.UTF8.GetBytes("gyogy6.HanasuBoard.v1");
        static string P(string n) { return System.IO.Path.Combine(Dir, n); }

        public static bool WriteBytes(string n, byte[] plain)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                byte[] enc = ProtectedData.Protect(plain, Salt, DataProtectionScope.CurrentUser);
                string tmp = P(n + ".tmp");
                File.WriteAllBytes(tmp, enc);
                if (File.Exists(P(n))) File.Replace(tmp, P(n), null); else File.Move(tmp, P(n));
                return true;
            }
            catch { return false; }
        }
        public static byte[] ReadBytes(string n)
        {
            if (!File.Exists(P(n))) return null;
            try { return ProtectedData.Unprotect(File.ReadAllBytes(P(n)), Salt, DataProtectionScope.CurrentUser); }
            catch { return null; }
        }
        public static void Remove(string n) { try { if (File.Exists(P(n))) File.Delete(P(n)); } catch { } }

        public static T Load<T>(string n) where T : class
        {
            if (!File.Exists(P(n))) return null;
            byte[] b = ReadBytes(n);
            if (b != null)
            {
                try { return (T)new XmlSerializer(typeof(T)).Deserialize(new MemoryStream(b)); }
                catch { }
            }
            try { File.Move(P(n), P(n + ".unreadable-" + DateTime.Now.ToString("yyyyMMddHHmmss"))); } catch { }
            return null;
        }
        public static bool Save<T>(string n, T v)
        {
            MemoryStream ms = new MemoryStream();
            new XmlSerializer(typeof(T)).Serialize(ms, v);
            return WriteBytes(n, ms.ToArray());
        }
        public static string[] InkFiles()
        {
            try { return Directory.GetFiles(Dir, "img-*.isf"); } catch { return new string[0]; }
        }
    }

    public static class C
    {
        public static readonly Brush Paper = B("#f2efe8"), Paper2 = B("#faf8f4"), Paper3 = B("#e6e2d9");
        public static readonly Brush Ink = B("#2a2d31"), Ink2 = B("#565a60"), Ink3 = B("#a9a59d");
        public static readonly Brush Accent = B("#9c4a33"), Dim = B("#802a2d31"), Clear = Brushes.Transparent;
        static Brush B(string h) { SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }
    }

    public class Ear
    {
        public RecognizerInfo Info;
        public StrAct OnPartial, OnFinal, OnError;
        SpeechRecognitionEngine eng;
        bool running, wantRun;
        readonly Dispatcher disp;

        public Ear(Dispatcher d) { disp = d; Info = FindJa(); }

        public static RecognizerInfo FindJa()
        {
            try
            {
                foreach (RecognizerInfo r in SpeechRecognitionEngine.InstalledRecognizers())
                    if (r.Culture.TwoLetterISOLanguageName == "ja") return r;
            }
            catch { }
            return null;
        }

        public static SpeechRecognitionEngine Create(RecognizerInfo ri)
        {
            SpeechRecognitionEngine e = new SpeechRecognitionEngine(ri);
            e.LoadGrammar(new DictationGrammar());
            return e;
        }

        void Post(Act a) { disp.BeginInvoke(DispatcherPriority.Normal, a); }

        public string Start()
        {
            wantRun = true;
            try
            {
                if (eng == null)
                {
                    eng = Create(Info);
                    eng.SpeechHypothesized += delegate(object s, SpeechHypothesizedEventArgs e) { string t = e.Result.Text; Post(delegate { if (OnPartial != null) OnPartial(t); }); };
                    eng.SpeechRecognized += delegate(object s, SpeechRecognizedEventArgs e) { string t = e.Result.Text; Post(delegate { if (OnFinal != null) OnFinal(t); }); };
                    eng.RecognizeCompleted += delegate(object s, RecognizeCompletedEventArgs e)
                    {
                        Exception err = e.Error;
                        Post(delegate
                        {
                            running = false;
                            if (err != null) { wantRun = false; if (OnError != null) OnError(err.Message); return; }
                            if (wantRun) { string m = Begin(); if (m != null && OnError != null) { wantRun = false; OnError(m); } }
                        });
                    };
                }
                if (running) return null;
                return Begin();
            }
            catch (Exception ex) { wantRun = false; return "声を文字にする仕組みを使えませんでした。（" + ex.Message + "）"; }
        }

        string Begin()
        {
            try { eng.SetInputToDefaultAudioDevice(); }
            catch (Exception ex) { return "マイクを使えませんでした。マイクがつながっているか確かめてください。（" + ex.Message + "）"; }
            try { eng.RecognizeAsync(RecognizeMode.Multiple); running = true; return null; }
            catch (Exception ex) { return "聞き取りを始められませんでした。（" + ex.Message + "）"; }
        }

        public void Stop()
        {
            wantRun = false;
            if (eng != null && running) { try { eng.RecognizeAsyncCancel(); } catch { } }
        }
    }

    public class Board
    {
        public const string Version = "0.1.1";
        static readonly double[] BIG = { 34, 42, 56 }, BODY = { 19, 23, 29 }, BTN = { 18, 21, 25 }, SMALL = { 15, 17, 19 };
        double Big { get { return BIG[P.Size]; } }
        double Body { get { return BODY[P.Size]; } }
        double BtnF { get { return BTN[P.Size]; } }
        double Small { get { return SMALL[P.Size]; } }
        static string Name(string who) { return who == "you" ? "あなた" : "わたし"; }

        public Grid Root;
        public Prefs P;
        public List<Entry> H;
        public List<Cat> Ph;
        public string listen, partial = "", note = "", writer = "me", mode = "text", fixedWriter;
        public int cat;
        public bool phEditing, catsMode;
        public Ear ear;
        readonly Dictionary<string, StrokeCollection> inkCache = new Dictionary<string, StrokeCollection>();
        static ControlTemplate btnTpl;

        Grid app;
        Half top, bottom;
        Border mid;
        Grid write, settings, modalLayer;
        TextBlock wrTitle, wrHint, mdTitle, mdMsg;
        Border segHost, toolHost;
        TextBox input, mdInput;
        Grid drawPane;
        DockPanel phrasePane;
        InkCanvas ink;
        Button btnSend, mdOk, mdCancel;
        WrapPanel tabs;
        StackPanel phBody, stBody;
        DockPanel phFoot;
        ScrollViewer stScroll;
        string drawMode = "pen";
        StrAct modalDone;

        class Half { public string Side; public DockPanel Root; public ScrollViewer Sv; public StackPanel Log; public StackPanel State; public Grid Ctl; }

        public Board(Dispatcher d)
        {
            P = Store.Load<Prefs>("settings.xml") ?? new Prefs();
            if (P.Size < 0 || P.Size > 2) P.Size = 1;
            H = Store.Load<List<Entry>>("history.xml") ?? new List<Entry>();
            Ph = Store.Load<List<Cat>>("phrases.xml");
            if (Ph == null) { Ph = DefaultPhrases(); SavePhrases(); }
            ear = new Ear(d);
            ear.OnPartial = delegate(string t) { if (listen != null) { partial = t; RenderLogs(); } };
            ear.OnFinal = delegate(string t)
            {
                t = (t ?? "").Trim();
                if (listen != null && t.Length > 0) AddEntry(listen, "speech", t, null);
                partial = ""; RenderLogs();
            };
            ear.OnError = delegate(string m) { note = "聞き取りが止まりました。もう一度「話す」を押してください。（" + m + "）"; listen = null; partial = ""; RenderAll(); };
            Build();
            PurgeOld();
            RenderAll();
        }

        static List<Cat> DefaultPhrases()
        {
            string[][] d = {
                new string[] { "返事", "はい", "いいえ", "わかりました", "わかりません", "もう一度言ってください", "ゆっくり話してください", "書いてください", "ちょっと待ってください" },
                new string[] { "あいさつ", "おはよう", "こんにちは", "ありがとう", "おやすみなさい", "いってきます", "ただいま" },
                new string[] { "体調", "元気です", "疲れました", "眠いです", "寒いです", "暑いです", "痛いところがあります", "気分が悪いです" },
                new string[] { "食事", "おなかがすきました", "のどがかわきました", "おいしいです", "もういりません", "お茶をください" },
                new string[] { "予定", "今日の予定は？", "何時ですか？", "出かけます", "もうすぐ帰ります", "あとで話しましょう" },
            };
            List<Cat> r = new List<Cat>();
            foreach (string[] a in d) { Cat c = new Cat(); c.Name = a[0]; for (int i = 1; i < a.Length; i++) c.Items.Add(a[i]); r.Add(c); }
            return r;
        }

        void SaveSettings() { Store.Save("settings.xml", P); }
        void SaveHistory() { Store.Save("history.xml", H); }
        void SavePhrases() { Store.Save("phrases.xml", Ph); }
        static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }
        static string NewId() { return Now().ToString("x") + Guid.NewGuid().ToString("N").Substring(0, 6); }

        static ControlTemplate BtnTemplate()
        {
            ControlTemplate t = new ControlTemplate(typeof(Button));
            FrameworkElementFactory b = new FrameworkElementFactory(typeof(Border));
            b.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
            b.SetBinding(Border.BackgroundProperty, TP(Control.BackgroundProperty));
            b.SetBinding(Border.BorderBrushProperty, TP(Control.BorderBrushProperty));
            b.SetBinding(Border.BorderThicknessProperty, TP(Control.BorderThicknessProperty));
            b.SetBinding(Border.PaddingProperty, TP(Control.PaddingProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            b.AppendChild(cp);
            t.VisualTree = b;
            Trigger pressed = new Trigger(); pressed.Property = Button.IsPressedProperty; pressed.Value = true;
            pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.72));
            Trigger off = new Trigger(); off.Property = UIElement.IsEnabledProperty; off.Value = false;
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.35));
            t.Triggers.Add(pressed); t.Triggers.Add(off);
            return t;
        }
        static Binding TP(DependencyProperty p) { Binding x = new Binding(p.Name); x.RelativeSource = RelativeSource.TemplatedParent; return x; }

        Button Btn(string text, string kind, RoutedEventHandler click)
        {
            if (btnTpl == null) btnTpl = BtnTemplate();
            Button b = new Button();
            b.Template = btnTpl;
            TextBlock tb = new TextBlock(); tb.Text = text; tb.TextWrapping = TextWrapping.Wrap; tb.TextAlignment = TextAlignment.Center;
            b.Content = tb;
            b.FontSize = BtnF; b.FontWeight = FontWeights.Bold;
            b.MinHeight = 56; b.Padding = new Thickness(12, 6, 12, 6); b.Margin = new Thickness(4);
            b.BorderThickness = new Thickness(2); b.Cursor = Cursors.Hand;
            Kind(b, kind);
            if (click != null) b.Click += click;
            return b;
        }
        static void Kind(Button b, string kind)
        {
            switch (kind)
            {
                case "fill": b.Background = C.Ink; b.Foreground = C.Paper2; b.BorderBrush = C.Ink; break;
                case "accent": b.Background = C.Accent; b.Foreground = C.Paper2; b.BorderBrush = C.Accent; break;
                case "off": b.Background = C.Paper3; b.Foreground = C.Ink2; b.BorderBrush = C.Paper3; break;
                case "ghost": b.Background = C.Clear; b.Foreground = C.Ink; b.BorderBrush = C.Clear; break;
                case "dash": b.Background = C.Paper2; b.Foreground = C.Ink2; b.BorderBrush = C.Ink3; break;
                default: b.Background = C.Paper2; b.Foreground = C.Ink; b.BorderBrush = C.Ink3; break;
            }
        }
        static TextBlock Txt(string s, double size, FontWeight w, Brush fg)
        {
            TextBlock t = new TextBlock(); t.Text = s; t.FontSize = size; t.FontWeight = w; t.Foreground = fg; t.TextWrapping = TextWrapping.Wrap;
            return t;
        }

        Border Seg(string[] labels, int cur, IntAct pick)
        {
            UniformGrid g = new UniformGrid(); g.Rows = 1;
            for (int i = 0; i < labels.Length; i++)
            {
                int k = i;
                Button b = Btn(labels[i], i == cur ? "fill" : "ghost", delegate { pick(k); });
                b.Margin = new Thickness(2); b.MinHeight = 52;
                g.Children.Add(b);
            }
            Border box = new Border(); box.Background = C.Paper3; box.CornerRadius = new CornerRadius(16); box.Padding = new Thickness(3); box.Child = g;
            return box;
        }
        static Border Card(string title, params UIElement[] kids)
        {
            StackPanel sp = new StackPanel();
            if (title != null) { TextBlock h = Txt(title, 20, FontWeights.Bold, C.Ink); h.Margin = new Thickness(0, 0, 0, 10); sp.Children.Add(h); }
            foreach (UIElement k in kids) if (k != null) sp.Children.Add(k);
            Border b = new Border(); b.Background = C.Paper2; b.BorderBrush = C.Ink3; b.BorderThickness = new Thickness(1);
            b.CornerRadius = new CornerRadius(18); b.Padding = new Thickness(16); b.Margin = new Thickness(0, 0, 0, 12); b.Child = sp;
            return b;
        }
        Grid Bar(string title, RoutedEventHandler back, out TextBlock titleBlock)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition());
            Button b = Btn("← もどる", null, back); b.HorizontalAlignment = HorizontalAlignment.Left;
            titleBlock = Txt(title, BtnF + 2, FontWeights.Bold, C.Ink);
            titleBlock.HorizontalAlignment = HorizontalAlignment.Center; titleBlock.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(titleBlock, 1);
            g.Children.Add(b); g.Children.Add(titleBlock);
            DockPanel.SetDock(g, Dock.Top);
            return g;
        }
        static Grid Sheet()
        {
            Grid g = new Grid(); g.Background = C.Paper; g.Visibility = Visibility.Collapsed;
            return g;
        }

        void Build()
        {
            Root = new Grid();
            Root.Background = C.Paper;
            Root.SetValue(TextElement.FontFamilyProperty, new FontFamily("Meiryo, MS UI Gothic, Segoe UI"));
            Root.SetValue(TextElement.ForegroundProperty, C.Ink);

            app = new Grid();
            app.RowDefinitions.Add(new RowDefinition()); app.RowDefinitions.Add(new RowDefinition()); app.RowDefinitions.Add(new RowDefinition());
            app.RowDefinitions[1].Height = GridLength.Auto;
            top = MakeHalf("you"); bottom = MakeHalf("me");
            top.Root.RenderTransformOrigin = new Point(0.5, 0.5);
            top.Root.RenderTransform = new RotateTransform(180);
            mid = new Border(); mid.Padding = new Thickness(10, 0, 10, 4);
            mid.BorderBrush = C.Paper3; mid.BorderThickness = new Thickness(0, 2, 0, 0);
            Button st = Btn("設定", null, delegate { OpenSettings(); });
            st.MinHeight = 44; st.FontSize = Small; st.HorizontalAlignment = HorizontalAlignment.Center;
            mid.Child = st;
            app.Children.Add(top.Root); app.Children.Add(mid); app.Children.Add(bottom.Root);
            Root.Children.Add(app);

            BuildWrite();
            BuildSettings();
            BuildModal();
            Root.Children.Add(write); Root.Children.Add(settings); Root.Children.Add(modalLayer);
        }

        Half MakeHalf(string side)
        {
            Half h = new Half(); h.Side = side;
            h.Root = new DockPanel(); h.Root.Margin = new Thickness(10); h.Root.LastChildFill = true;
            h.Ctl = new Grid(); DockPanel.SetDock(h.Ctl, Dock.Bottom);
            h.State = new StackPanel(); h.State.Orientation = Orientation.Horizontal; h.State.HorizontalAlignment = HorizontalAlignment.Center;
            h.State.MinHeight = 30; DockPanel.SetDock(h.State, Dock.Bottom);
            h.Sv = new ScrollViewer(); h.Sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;

            Grid fill = new Grid();
            Binding vh = new Binding("ViewportHeight"); vh.Source = h.Sv; fill.SetBinding(FrameworkElement.MinHeightProperty, vh);
            h.Log = new StackPanel(); h.Log.VerticalAlignment = VerticalAlignment.Bottom;
            fill.Children.Add(h.Log);
            h.Sv.Content = fill;
            h.Root.Children.Add(h.Ctl); h.Root.Children.Add(h.State); h.Root.Children.Add(h.Sv);
            return h;
        }

        UIElement LineEl(string side, Entry e, string who, string text, bool latest, bool live)
        {
            bool mine = P.Layout == "face" ? who == side : who == "me";
            StackPanel sp = new StackPanel();
            sp.HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            sp.Margin = mine ? new Thickness(60, 4, 0, 4) : new Thickness(0, 4, 60, 4);
            if (P.Layout == "single")
            {
                TextBlock w = Txt(Name(who), Small * 0.9, FontWeights.Bold, C.Ink2);
                w.Margin = new Thickness(6, 0, 6, 2); w.HorizontalAlignment = sp.HorizontalAlignment;
                sp.Children.Add(w);
            }
            Border say = new Border();
            say.CornerRadius = mine ? new CornerRadius(18, 6, 18, 18) : new CornerRadius(6, 18, 18, 18);
            say.Padding = latest ? new Thickness(16, 10, 16, 10) : new Thickness(14, 8, 14, 8);
            say.Background = mine ? C.Paper3 : C.Paper2;
            say.BorderBrush = mine ? C.Paper3 : C.Ink3;
            say.BorderThickness = new Thickness(2);
            say.HorizontalAlignment = sp.HorizontalAlignment;
            StrokeCollection sc = e != null && e.Ink ? InkOf(e) : null;
            if (sc != null)
            {
                Rect r = sc.GetBounds();
                StrokeCollection c = sc.Clone();
                c.Transform(new Matrix(1, 0, 0, 1, 12 - r.X, 12 - r.Y), false);
                InkPresenter ip = new InkPresenter(); ip.Strokes = c; ip.Width = r.Width + 24; ip.Height = r.Height + 24;
                Viewbox vb = new Viewbox(); vb.Stretch = Stretch.Uniform; vb.StretchDirection = StretchDirection.DownOnly;
                vb.MaxHeight = latest ? 260 : 160; vb.Child = ip;
                Border white = new Border(); white.Background = Brushes.White; white.CornerRadius = new CornerRadius(10); white.Child = vb;
                say.Child = white;
            }
            else
            {
                TextBlock t = Txt(text, latest ? Big : Body, latest ? FontWeights.Bold : FontWeights.SemiBold, live ? C.Ink2 : C.Ink);
                t.LineHeight = (latest ? Big : Body) * 1.42;
                say.Child = t;
            }
            sp.Children.Add(say);
            return sp;
        }

        StrokeCollection InkOf(Entry e)
        {
            StrokeCollection sc;
            if (inkCache.TryGetValue(e.Id, out sc)) return sc;
            sc = null;
            byte[] b = Store.ReadBytes("img-" + e.Id + ".isf");
            if (b != null) { try { sc = new StrokeCollection(new MemoryStream(b)); } catch { sc = null; } }
            inkCache[e.Id] = sc;
            return sc;
        }

        public void RenderLogs()
        {
            int from = Math.Max(0, H.Count - 60);
            foreach (Half h in new Half[] { top, bottom })
            {
                h.Log.Children.Clear();
                if (H.Count == 0 && listen == null)
                {
                    TextBlock hint = Txt(P.Layout == "face"
                        ? "「話す」を押して話すと、ここに文字が出ます。向かいの人の画面にも、同じ文字が出ます。"
                        : "「わたしが話す」か「あなたが話す」を押して話すと、ここに文字が出ます。", Body, FontWeights.Normal, C.Ink2);
                    hint.TextAlignment = TextAlignment.Center; hint.Margin = new Thickness(8);
                    h.Log.Children.Add(hint);
                }
                for (int i = from; i < H.Count; i++)
                {
                    Entry e = H[i];
                    bool latest = i == H.Count - 1 && partial.Length == 0;
                    string text = e.Ink && InkOf(e) == null ? "（手書き）" : e.Text;
                    h.Log.Children.Add(LineEl(h.Side, e, e.Who, text, latest, false));
                }
                if (listen != null && partial.Length > 0) h.Log.Children.Add(LineEl(h.Side, null, listen, partial, true, true));
                if (note.Length > 0)
                {
                    Border n = new Border(); n.Background = C.Paper3; n.CornerRadius = new CornerRadius(14); n.Padding = new Thickness(14, 10, 14, 10);
                    n.Margin = new Thickness(0, 6, 0, 0); n.Child = Txt(note, Small, FontWeights.SemiBold, C.Ink);
                    h.Log.Children.Add(n);
                }
                ScrollViewer sv = h.Sv;
                sv.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, (Act)delegate { sv.ScrollToEnd(); });
            }
        }

        public void RenderControls()
        {
            bool single = P.Layout == "single";
            top.Root.Visibility = single ? Visibility.Collapsed : Visibility.Visible;
            if (single)
            {
                Grid.SetRow(bottom.Root, 0); Grid.SetRow(mid, 1);
                app.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star); app.RowDefinitions[2].Height = new GridLength(0);
            }
            else
            {
                Grid.SetRow(top.Root, 0); Grid.SetRow(mid, 1); Grid.SetRow(bottom.Root, 2);
                app.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star); app.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
            }
            foreach (Half h in new Half[] { top, bottom })
            {
                h.Ctl.Children.Clear(); h.Ctl.ColumnDefinitions.Clear(); h.State.Children.Clear();
                if (listen != null)
                {
                    Ellipse dot = new Ellipse(); dot.Width = dot.Height = 12; dot.Fill = C.Accent; dot.Margin = new Thickness(0, 0, 8, 0); dot.VerticalAlignment = VerticalAlignment.Center;
                    DoubleAnimation pulse = new DoubleAnimation(1, 0.25, new Duration(TimeSpan.FromSeconds(0.7)));
                    pulse.AutoReverse = true; pulse.RepeatBehavior = RepeatBehavior.Forever;
                    dot.BeginAnimation(UIElement.OpacityProperty, pulse);
                    h.State.Children.Add(dot);
                    h.State.Children.Add(Txt(Name(listen) + "の声を聞いています", Small, FontWeights.Bold, C.Accent));
                }
                List<Button> bs = new List<Button>();
                List<double> ws = new List<double>();
                if (single) { bs.Add(Talk("me", true)); ws.Add(1); bs.Add(Talk("you", true)); ws.Add(1); }
                else { bs.Add(Talk(h.Side, false)); ws.Add(2); }
                string side = h.Side;
                bs.Add(Btn("書く", null, delegate { OpenWrite(single ? null : side); })); ws.Add(single ? 0.8 : 1);
                for (int i = 0; i < bs.Count; i++)
                {
                    ColumnDefinition cd = new ColumnDefinition(); cd.Width = new GridLength(ws[i], GridUnitType.Star);
                    h.Ctl.ColumnDefinitions.Add(cd);
                    bs[i].MinHeight = 76; bs[i].FontSize = BtnF + 2;
                    Grid.SetColumn(bs[i], i); h.Ctl.Children.Add(bs[i]);
                }
            }
        }

        Button Talk(string who, bool single)
        {
            bool on = listen == who, usable = ear.Info != null;
            string label = on ? "■ 止める" : !usable ? "声は使えません" : single ? Name(who) + "が話す" : "話す";
            return Btn(label, on ? "accent" : usable ? "fill" : "off", delegate { ToggleTalk(who); });
        }

        public void RenderAll()
        {
            RenderControls(); RenderLogs();
        }

        void ToggleTalk(string who)
        {
            if (listen == who) { StopListening(); return; }
            if (ear.Info == null)
            {
                note = "この PC には、日本語の声を文字にする仕組みがありません。「書く」で伝えてください。";
                RenderLogs(); return;
            }
            if (listen != null)
            {
                if (partial.Trim().Length > 0) AddEntry(listen, "speech", partial.Trim(), null);
                partial = ""; listen = who; RenderAll(); return;
            }
            listen = who; partial = ""; note = "";
            RenderAll();
            string err = ear.Start();
            if (err != null) { note = err; listen = null; RenderAll(); }
        }
        void StopListening()
        {
            string had = listen; listen = null;
            if (had != null && partial.Trim().Length > 0) AddEntry(had, "speech", partial.Trim(), null);
            partial = "";
            ear.Stop();
            RenderAll();
        }

        void AddEntry(string who, string kind, string text, StrokeCollection strokes)
        {
            Entry e = new Entry(); e.Id = NewId(); e.T = Now(); e.Who = who; e.Kind = kind; e.Text = text;
            if (strokes != null)
            {
                MemoryStream ms = new MemoryStream(); strokes.Save(ms);
                if (Store.WriteBytes("img-" + e.Id + ".isf", ms.ToArray())) { e.Ink = true; inkCache[e.Id] = strokes.Clone(); }
                else e.Text = "（手書きを保存できませんでした）";
            }
            H.Add(e); SaveHistory();
        }

        void BuildModal()
        {
            modalLayer = new Grid(); modalLayer.Background = C.Dim; modalLayer.Visibility = Visibility.Collapsed;
            Border box = new Border(); box.Background = C.Paper2; box.CornerRadius = new CornerRadius(22); box.Padding = new Thickness(20);
            box.MaxWidth = 640; box.Margin = new Thickness(16); box.VerticalAlignment = VerticalAlignment.Center;
            StackPanel sp = new StackPanel();
            mdTitle = Txt("", 22, FontWeights.Bold, C.Ink); mdTitle.Margin = new Thickness(0, 0, 0, 10);
            mdMsg = Txt("", 20, FontWeights.Bold, C.Ink); mdMsg.Margin = new Thickness(0, 0, 0, 10);
            mdInput = new TextBox(); mdInput.FontSize = 22; mdInput.Padding = new Thickness(8); mdInput.MinHeight = 56;
            mdInput.BorderBrush = C.Ink3; mdInput.BorderThickness = new Thickness(2); mdInput.Margin = new Thickness(0, 0, 0, 10);
            mdInput.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; CloseModal(true); } };
            UniformGrid acts = new UniformGrid(); acts.Rows = 1;
            mdCancel = Btn("やめる", null, delegate { CloseModal(false); });
            mdOk = Btn("", "accent", delegate { CloseModal(true); });
            acts.Children.Add(mdCancel); acts.Children.Add(mdOk);
            sp.Children.Add(mdTitle); sp.Children.Add(mdMsg); sp.Children.Add(mdInput); sp.Children.Add(acts);
            box.Child = sp;
            modalLayer.Children.Add(box);
        }

        void Modal(string title, string msg, bool askInput, string value, string ok, StrAct done)
        {
            mdTitle.Text = title;
            mdMsg.Text = msg ?? ""; mdMsg.Visibility = string.IsNullOrEmpty(msg) ? Visibility.Collapsed : Visibility.Visible;
            mdInput.Text = value ?? ""; mdInput.Visibility = askInput ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)mdOk.Content).Text = ok;
            ((TextBlock)mdCancel.Content).Text = "やめる";
            Kind(mdOk, askInput ? "fill" : "accent");
            mdInput.Tag = askInput;
            modalDone = done;
            modalLayer.Visibility = Visibility.Visible;
            if (askInput) { mdInput.Dispatcher.BeginInvoke(DispatcherPriority.Input, (Act)delegate { mdInput.Focus(); mdInput.SelectAll(); }); }
        }
        void CloseModal(bool ok)
        {
            bool asked = mdInput.Tag is bool && (bool)mdInput.Tag;
            string v = null;
            if (ok) v = asked ? (mdInput.Text.Trim().Length > 0 ? mdInput.Text.Trim() : null) : "ok";
            modalLayer.Visibility = Visibility.Collapsed;
            StrAct d = modalDone; modalDone = null;
            if (d != null) d(v);
        }

        public void Offer(string title, string msg, string ok, string cancel, Act yes)
        {
            Modal(title, msg, false, null, ok, delegate(string v) { if (v != null) yes(); });
            ((TextBlock)mdCancel.Content).Text = cancel;
            Kind(mdOk, "fill");
        }
        public void Notice(string text) { note = text; RenderLogs(); }
        void Confirm(string title, string msg, string ok, Act yes) { Modal(title, msg, false, null, ok, delegate(string v) { if (v != null) yes(); }); }
        void AskText(string title, string value, StrAct got) { Modal(title, null, true, value, "保存", delegate(string v) { if (v != null) got(v); }); }

        void BuildWrite()
        {
            write = Sheet();
            DockPanel dp = new DockPanel(); dp.Margin = new Thickness(10); dp.LastChildFill = true;
            dp.Children.Add(Bar("書く", delegate { LeaveWrite(); }, out wrTitle));
            wrHint = Txt("", Small, FontWeights.SemiBold, C.Ink2); wrHint.TextAlignment = TextAlignment.Center; DockPanel.SetDock(wrHint, Dock.Top);
            dp.Children.Add(wrHint);
            segHost = new Border(); segHost.Margin = new Thickness(0, 6, 0, 6); DockPanel.SetDock(segHost, Dock.Top);
            dp.Children.Add(segHost);
            btnSend = Btn("見せる", "fill", delegate { SendWrite(); });
            btnSend.MinHeight = 80; DockPanel.SetDock(btnSend, Dock.Bottom);
            dp.Children.Add(btnSend);

            Grid body = new Grid();
            input = new TextBox();
            input.TextWrapping = TextWrapping.Wrap; input.AcceptsReturn = true; input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            input.FontWeight = FontWeights.Bold; input.Padding = new Thickness(12);
            input.Background = C.Paper2; input.BorderBrush = C.Ink3; input.BorderThickness = new Thickness(2); input.Margin = new Thickness(4);
            input.TextChanged += delegate { UpdateSend(); };
            input.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { e.Handled = true; SendWrite(); } };

            drawPane = new Grid();
            drawPane.RowDefinitions.Add(new RowDefinition()); drawPane.RowDefinitions.Add(new RowDefinition());
            drawPane.RowDefinitions[0].Height = GridLength.Auto;
            toolHost = new Border();
            ink = new InkCanvas(); ink.Background = Brushes.White;
            DrawingAttributes da = new DrawingAttributes(); da.Color = ((SolidColorBrush)C.Ink).Color; da.Width = da.Height = 7; da.FitToCurve = true;
            ink.DefaultDrawingAttributes = da;
            ink.EraserShape = new EllipseStylusShape(44, 44);
            ink.Strokes.StrokesChanged += delegate { UpdateSend(); };
            Border inkBox = new Border(); inkBox.BorderBrush = C.Ink3; inkBox.BorderThickness = new Thickness(2); inkBox.CornerRadius = new CornerRadius(18);
            inkBox.Background = Brushes.White; inkBox.Margin = new Thickness(4); inkBox.Child = ink; inkBox.ClipToBounds = true;
            Grid.SetRow(inkBox, 1);
            drawPane.Children.Add(toolHost); drawPane.Children.Add(inkBox);

            phrasePane = new DockPanel(); phrasePane.LastChildFill = true;
            tabs = new WrapPanel();
            Border tabBox = new Border(); tabBox.Background = C.Paper3; tabBox.CornerRadius = new CornerRadius(18); tabBox.Padding = new Thickness(3); tabBox.Child = tabs;
            tabBox.Margin = new Thickness(0, 0, 0, 6); DockPanel.SetDock(tabBox, Dock.Top);
            phFoot = new DockPanel(); DockPanel.SetDock(phFoot, Dock.Bottom);
            ScrollViewer phScroll = new ScrollViewer(); phScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            phBody = new StackPanel(); phScroll.Content = phBody;
            phrasePane.Children.Add(tabBox); phrasePane.Children.Add(phFoot); phrasePane.Children.Add(phScroll);

            body.Children.Add(input); body.Children.Add(drawPane); body.Children.Add(phrasePane);
            dp.Children.Add(body);
            write.Children.Add(dp);
        }

        void OpenWrite(string side)
        {
            if (listen != null) StopListening();
            fixedWriter = side; writer = side ?? "me";
            write.Visibility = Visibility.Visible;
            RenderWrite();
            if (mode == "text") input.Dispatcher.BeginInvoke(DispatcherPriority.Input, (Act)delegate { input.Focus(); });
        }
        void CloseWrite() { write.Visibility = Visibility.Collapsed; }
        void LeaveWrite()
        {
            bool dirty = (mode == "text" && input.Text.Trim().Length > 0) || (mode == "draw" && ink.Strokes.Count > 0);
            Act go = delegate { input.Text = ""; ink.Strokes.Clear(); CloseWrite(); };
            if (dirty) Confirm("書いたものを消して戻りますか", null, "消して戻る", go); else go();
        }
        void UpdateSend() { btnSend.IsEnabled = mode == "draw" ? ink.Strokes.Count > 0 : input.Text.Trim().Length > 0; }

        public void RenderWrite()
        {
            int m = mode == "text" ? 0 : mode == "draw" ? 1 : 2;
            segHost.Child = Seg(new string[] { "文字", "手書き", "定型文" }, m, delegate(int i)
            {
                mode = i == 0 ? "text" : i == 1 ? "draw" : "phrase";
                if (mode == "phrase") { phEditing = false; catsMode = false; }
                RenderWrite();
                if (mode == "text") input.Focus();
            });
            input.FontSize = Big;
            input.Visibility = mode == "text" ? Visibility.Visible : Visibility.Collapsed;
            drawPane.Visibility = mode == "draw" ? Visibility.Visible : Visibility.Collapsed;
            phrasePane.Visibility = mode == "phrase" ? Visibility.Visible : Visibility.Collapsed;
            btnSend.Visibility = mode == "phrase" ? Visibility.Collapsed : Visibility.Visible;
            ((TextBlock)btnSend.Content).Text = "見せる"; btnSend.FontSize = BtnF + 2;
            wrTitle.Text = Name(writer) + "が書く"; wrTitle.FontSize = BtnF + 2;
            wrHint.Text = fixedWriter == "you" ? "画面を自分のほうに向けて書いてください。" : "";
            wrHint.Visibility = fixedWriter == "you" ? Visibility.Visible : Visibility.Collapsed;

            Grid tools = new Grid();
            tools.ColumnDefinitions.Add(new ColumnDefinition()); tools.ColumnDefinitions.Add(new ColumnDefinition());
            tools.ColumnDefinitions[0].Width = new GridLength(2, GridUnitType.Star);
            Border penSeg = Seg(new string[] { "ペン", "消しゴム" }, drawMode == "pen" ? 0 : 1, delegate(int i) { drawMode = i == 0 ? "pen" : "eraser"; RenderWrite(); });
            Button clr = Btn("全部消す", null, delegate { ink.Strokes.Clear(); });
            Grid.SetColumn(clr, 1);
            tools.Children.Add(penSeg); tools.Children.Add(clr);
            toolHost.Child = tools;
            ink.EditingMode = drawMode == "pen" ? InkCanvasEditingMode.Ink : InkCanvasEditingMode.EraseByPoint;
            if (mode == "phrase") RenderPhrases();
            UpdateSend();
        }

        void SendWrite()
        {
            if (mode == "draw")
            {
                if (ink.Strokes.Count == 0) return;
                AddEntry(writer, "drawing", "（手書き）", ink.Strokes.Clone());
                ink.Strokes.Clear();
            }
            else
            {
                string t = input.Text.Trim(); if (t.Length == 0) return;
                AddEntry(writer, "typed", t, null); input.Text = "";
            }
            CloseWrite(); RenderLogs();
        }

        Cat CurCat() { if (Ph.Count == 0) return null; return Ph[Math.Min(cat, Ph.Count - 1)]; }
        static bool Move<T>(List<T> a, int i, int d) { int j = i + d; if (j < 0 || j >= a.Count) return false; T x = a[i]; a[i] = a[j]; a[j] = x; return true; }

        public void RenderPhrases()
        {
            if (cat >= Ph.Count) cat = Math.Max(0, Ph.Count - 1);
            tabs.Children.Clear();
            for (int i = 0; i < Ph.Count; i++)
            {
                int k = i;
                Button b = Btn(Ph[i].Name, i == cat ? "fill" : "ghost", delegate { cat = k; RenderPhrases(); });
                b.MinHeight = 50; b.Margin = new Thickness(2);
                tabs.Children.Add(b);
            }
            phFoot.Children.Clear();
            Button edit = Btn(phEditing ? "直し終わる" : "定型文を直す", phEditing ? "fill" : null, delegate { phEditing = !phEditing; catsMode = false; RenderPhrases(); });
            edit.FontSize = Small;
            if (phEditing)
            {
                Button cats = Btn("分類の整理", null, delegate { catsMode = true; RenderPhrases(); }); cats.FontSize = Small;
                DockPanel.SetDock(cats, Dock.Right); phFoot.Children.Add(cats);
            }
            phFoot.Children.Add(edit);

            phBody.Children.Clear();
            if (catsMode) { RenderCats(); return; }
            Cat c = CurCat();
            if (c == null) { phBody.Children.Add(Txt("「定型文を直す」→「分類の整理」で分類を作れます。", Body, FontWeights.Normal, C.Ink2)); return; }
            if (!phEditing)
            {
                UniformGrid g = new UniformGrid(); g.Columns = 3;
                foreach (string p in c.Items)
                {
                    string text = p;
                    Button b = Btn(text, null, delegate { SendPhrase(text); }); b.MinHeight = 92; b.FontSize = BtnF + 2;
                    g.Children.Add(b);
                }
                Button add = Btn("＋ 文を追加", "dash", delegate { AddPhrase(); }); add.MinHeight = 92;
                g.Children.Add(add);
                phBody.Children.Add(g);
                return;
            }
            for (int i = 0; i < c.Items.Count; i++)
            {
                int k = i; Cat cc = c;
                phBody.Children.Add(ERow(c.Items[i],
                    Btn("直す", null, delegate { AskText("文を直す", cc.Items[k], delegate(string v) { cc.Items[k] = v; SavePhrases(); RenderPhrases(); }); }),
                    Btn("上へ", null, delegate { if (Move(cc.Items, k, -1)) { SavePhrases(); RenderPhrases(); } }),
                    Btn("下へ", null, delegate { if (Move(cc.Items, k, 1)) { SavePhrases(); RenderPhrases(); } }),
                    Btn("消す", "accent", delegate { Confirm("この文を消しますか", cc.Items[k], "消す", delegate { cc.Items.RemoveAt(k); SavePhrases(); RenderPhrases(); }); })));
            }
            phBody.Children.Add(ERow(null, Btn("＋ 文を追加", "fill", delegate { AddPhrase(); })));
        }
        void RenderCats()
        {
            for (int i = 0; i < Ph.Count; i++)
            {
                int k = i; Cat c = Ph[i];
                phBody.Children.Add(ERow(c.Name + "（" + c.Items.Count + "）",
                    Btn("名前", null, delegate { AskText("分類の名前", c.Name, delegate(string v) { c.Name = v; SavePhrases(); RenderPhrases(); }); }),
                    Btn("前へ", null, delegate { if (Move(Ph, k, -1)) { SavePhrases(); RenderPhrases(); } }),
                    Btn("後へ", null, delegate { if (Move(Ph, k, 1)) { SavePhrases(); RenderPhrases(); } }),
                    Btn("消す", "accent", delegate { Confirm("この分類と中の文をすべて消しますか", c.Name, "消す", delegate { Ph.RemoveAt(k); cat = 0; SavePhrases(); RenderPhrases(); }); })));
            }
            phBody.Children.Add(ERow(null,
                Btn("＋ 分類を追加", "fill", delegate { AskText("分類を追加", "", delegate(string v) { Cat n = new Cat(); n.Name = v; Ph.Add(n); cat = Ph.Count - 1; SavePhrases(); RenderPhrases(); }); }),
                Btn("← 定型文にもどる", null, delegate { catsMode = false; RenderPhrases(); })));
        }
        Border ERow(string title, params Button[] bs)
        {
            StackPanel sp = new StackPanel();
            if (title != null) { TextBlock t = Txt(title, Body, FontWeights.Bold, C.Ink); t.Margin = new Thickness(4, 2, 4, 4); sp.Children.Add(t); }
            UniformGrid g = new UniformGrid(); g.Rows = 1;
            foreach (Button b in bs) { b.MinHeight = 52; b.FontSize = Small + 1; g.Children.Add(b); }
            sp.Children.Add(g);
            Border box = new Border(); box.Background = C.Paper2; box.BorderBrush = C.Ink3; box.BorderThickness = new Thickness(1);
            box.CornerRadius = new CornerRadius(16); box.Padding = new Thickness(8); box.Margin = new Thickness(0, 0, 0, 8); box.Child = sp;
            return box;
        }
        void AddPhrase()
        {
            Cat c = CurCat();
            if (c == null) { c = new Cat(); c.Name = "よく使う"; Ph.Add(c); cat = 0; }
            Cat cc = c;
            AskText("「" + c.Name + "」に文を追加", "", delegate(string v) { cc.Items.Add(v); SavePhrases(); RenderPhrases(); });
        }
        void SendPhrase(string text) { AddEntry(writer, "phrase", text, null); CloseWrite(); RenderLogs(); }

        void BuildSettings()
        {
            settings = Sheet();
            DockPanel dp = new DockPanel(); dp.Margin = new Thickness(10);
            TextBlock dummy;
            dp.Children.Add(Bar("設定", delegate { CloseSettings(); }, out dummy));
            stScroll = new ScrollViewer(); stScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; stScroll.Margin = new Thickness(0, 8, 0, 0);
            stBody = new StackPanel(); stBody.MaxWidth = 900; stScroll.Content = stBody;
            dp.Children.Add(stScroll);
            settings.Children.Add(dp);
        }
        void OpenSettings() { if (listen != null) StopListening(); settings.Visibility = Visibility.Visible; RenderSettings(); }
        void CloseSettings() { settings.Visibility = Visibility.Collapsed; RenderAll(); }
        TextBlock Para(string s) { TextBlock t = Txt(s, Small, FontWeights.Normal, C.Ink2); t.Margin = new Thickness(0, 10, 0, 0); t.LineHeight = Small * 1.7; return t; }
        UIElement KV(string k, string v, bool ng)
        {
            DockPanel d = new DockPanel(); d.Margin = new Thickness(0, 6, 0, 6);
            TextBlock b = Txt(v, Small, FontWeights.Bold, ng ? C.Accent : C.Ink); DockPanel.SetDock(b, Dock.Right);
            d.Children.Add(b); d.Children.Add(Txt(k, Small, FontWeights.Normal, C.Ink));
            return d;
        }
        public void RenderSettings()
        {
            double keep = stScroll.VerticalOffset;
            stBody.Children.Clear();
            stBody.Children.Add(Card("文字の大きさ", Seg(new string[] { "大", "特大", "最大" }, P.Size, delegate(int i) { P.Size = i; SaveSettings(); RenderSettings(); })));
            stBody.Children.Add(Card("画面",
                Seg(new string[] { "ひとつの画面", "向かい合わせ" }, P.Layout == "face" ? 1 : 0, delegate(int i) { P.Layout = i == 1 ? "face" : "single"; SaveSettings(); RenderSettings(); }),
                Para("ひとつの画面：2 人で同じ画面を見るときに。向かい合わせ：ノート PC を平らに広げて、上半分を向かいの人に向けて使います。")));
            bool has = ear.Info != null;
            Button train = Btn("Windows の音声認識の設定を開く", null, delegate
            {
                try { Process.Start("control.exe", "/name Microsoft.SpeechRecognition"); }
                catch { note = "設定を開けませんでした。コントロールパネルの「音声認識」を開いてください。"; }
            });
            train.FontSize = Small; train.HorizontalAlignment = HorizontalAlignment.Left; train.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            stBody.Children.Add(Card("声を文字にする",
                KV("日本語の声を文字にする仕組み", has ? "あります" : "この PC にはありません", !has),
                has ? KV("名前", ear.Info.Name, false) : null,
                Para("声はこの PC の中だけで文字にします。インターネットは使いません。"),
                Para(has ? "聞き取りが悪いときは、Windows の「音声認識」で「音声トレーニング」をすると良くなります。マイクの音量もここで合わせられます。"
                         : "日本語版の Windows Vista には、ふつう日本語の音声認識が入っています。無いときも、「書く」（文字・手書き・定型文）で会話できます。"),
                train));
            Button del = Btn("会話をすべて消す", "accent", delegate
            {
                Confirm("会話をすべて消しますか", "元に戻せません。", "すべて消す", delegate { ClearHistory(); RenderSettings(); });
            });
            del.HorizontalAlignment = HorizontalAlignment.Left;
            stBody.Children.Add(Card("記録",
                Txt("会話を残す期間", Small, FontWeights.Bold, C.Ink2),
                Seg(new string[] { "ずっと", "1日", "7日", "30日" }, P.Days == 1 ? 1 : P.Days == 7 ? 2 : P.Days == 30 ? 3 : 0,
                    delegate(int i) { P.Days = i == 1 ? 1 : i == 2 ? 7 : i == 3 ? 30 : 0; SaveSettings(); PurgeOld(); RenderSettings(); }),
                Para("このアプリはインターネットにつながりません。会話は Windows のこのユーザーだけが読める形（暗号化）で、この PC の中に保存します。"),
                Para("保存場所：" + Store.Dir),
                del));
            stBody.Children.Add(Para("はなすボード Windows 版 " + Version));
            stScroll.ScrollToVerticalOffset(keep);
        }
        void ClearHistory()
        {
            foreach (string f in Store.InkFiles()) Store.Remove(System.IO.Path.GetFileName(f));
            H.Clear(); inkCache.Clear(); SaveHistory();
        }
        public void PurgeOld()
        {
            if (P.Days <= 0) return;
            long cut = Now() - P.Days * 86400000L;
            int before = H.Count;
            H.RemoveAll(delegate(Entry e)
            {
                if (e.T >= cut) return false;
                if (e.Ink) { Store.Remove("img-" + e.Id + ".isf"); inkCache.Remove(e.Id); }
                return true;
            });
            if (H.Count != before) SaveHistory();
        }

        public bool OnBack()
        {
            if (modalLayer.Visibility == Visibility.Visible) { CloseModal(false); return true; }
            if (write.Visibility == Visibility.Visible && mode == "phrase" && (phEditing || catsMode)) { phEditing = false; catsMode = false; RenderPhrases(); return true; }
            if (write.Visibility == Visibility.Visible) { LeaveWrite(); return true; }
            if (settings.Visibility == Visibility.Visible) { CloseSettings(); return true; }
            if (listen != null) { StopListening(); return true; }
            return false;
        }

        public void TestShow(string what)
        {
            write.Visibility = settings.Visibility = modalLayer.Visibility = Visibility.Collapsed;
            if (what == "write-text") { OpenWrite(null); mode = "text"; input.Text = "あしたは 10 時に病院です"; RenderWrite(); }
            if (what == "write-draw") { OpenWrite(null); mode = "draw"; RenderWrite(); }
            if (what == "write-phrase") { OpenWrite(null); mode = "phrase"; RenderWrite(); }
            if (what == "phrase-edit") { OpenWrite(null); mode = "phrase"; phEditing = true; RenderWrite(); }
            if (what == "settings") OpenSettings();
            if (what == "modal") Confirm("会話をすべて消しますか", "元に戻せません。", "すべて消す", delegate { });
        }
        public InkCanvas TestInk { get { return ink; } }
    }

    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Store.Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HanasuBoard");
            if (args.Length >= 2 && args[0] == "--selftest") return SelfTest.Run(args[1]);

            Application app = new Application();
            app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                MessageBox.Show("画面の不具合：" + e.Exception.Message, "はなすボード");
                e.Handled = true;
            };
            Window w = new Window();
            w.Title = "はなすボード";
            w.Width = 1000; w.Height = 760; w.MinWidth = 640; w.MinHeight = 520;
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.Background = C.Paper;
            try { w.Icon = BitmapFrame.Create(Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.png")); } catch { }
            Board board = new Board(w.Dispatcher);
            w.Content = board.Root;
            w.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape && board.OnBack()) e.Handled = true; };
            w.Activated += delegate { board.PurgeOld(); board.RenderLogs(); };
            w.Closing += delegate { board.ear.Stop(); };
            w.Loaded += delegate { Installer.OfferIfNeeded(board, app); };
            return app.Run(w);
        }
    }

    public static class Installer
    {
        public static string AppDir { get { return System.IO.Path.Combine(Store.Dir, "app"); } }
        public static string Target { get { return System.IO.Path.Combine(AppDir, "HanasuBoard.exe"); } }
        public static string DesktopDir;
        static string Desktop { get { return DesktopDir ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }
        public static string Shortcut { get { return System.IO.Path.Combine(Desktop, "はなすボード.lnk"); } }

        static string InstalledVersion()
        {
            try { return File.Exists(Target) ? FileVersionInfo.GetVersionInfo(Target).FileVersion : null; } catch { return null; }
        }
        static bool RunningInstalled()
        {
            string me = System.IO.Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
            return string.Equals(me, System.IO.Path.GetFullPath(Target), StringComparison.OrdinalIgnoreCase);
        }

        public static void OfferIfNeeded(Board board, Application app)
        {
            if (RunningInstalled()) return;
            string have = InstalledVersion();
            string mine = FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).FileVersion;
            if (have == mine && File.Exists(Shortcut)) return;
            string title = have == null ? "この PC に入れますか" : "新しい版に入れ替えますか";
            string msg = "「入れる」を押すと、デスクトップに「はなすボード」ができます。次からは、それをダブルクリックして開きます。USB メモリは外してかまいません。";
            board.Offer(title, msg, "入れる", "今回だけ使う", delegate
            {
                string err = Install();
                if (err != null) { board.Notice("この PC に入れられませんでした。今回はこのまま使えます。（" + err + "）"); return; }
                try { Process.Start(Target); app.Shutdown(); }
                catch { board.Notice("入れました。次からはデスクトップの「はなすボード」から開いてください。"); }
            });
        }

        public static string Install()
        {
            try
            {
                Directory.CreateDirectory(AppDir);
                string src = Assembly.GetExecutingAssembly().Location;
                string tmp = Target + ".new";
                File.Copy(src, tmp, true);
                if (File.Exists(Target)) File.Delete(Target);
                File.Move(tmp, Target);
                MakeShortcut(Shortcut, Target);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        static void MakeShortcut(string lnk, string target)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            try
            {
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { System.IO.Path.GetDirectoryName(target) });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "はなすボード" });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                System.Runtime.InteropServices.Marshal.ReleaseComObject(sc);
            }
            finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(sh); }
        }
    }

    public static class SelfTest
    {
        static StringBuilder log = new StringBuilder();
        static int fails;
        static void Ok(bool cond, string what) { log.AppendLine((cond ? "OK   " : "FAIL ") + what); if (!cond) fails++; }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            Store.Dir = System.IO.Path.Combine(outDir, "data");
            if (Directory.Exists(Store.Dir)) Directory.Delete(Store.Dir, true);
            log.AppendLine("CLR " + Environment.Version + " / OS " + Environment.OSVersion);
            try
            {
                Board b = new Board(Dispatcher.CurrentDispatcher);
                Ok(b.Ph.Count == 5 && CountPhrases(b) == 31, "定型文の初期値 5 分類 31 文（Android 版と同じ） (" + CountPhrases(b) + ")");
                Ok(File.Exists(System.IO.Path.Combine(Store.Dir, "phrases.xml")), "定型文を保存");
                byte[] raw = File.ReadAllBytes(System.IO.Path.Combine(Store.Dir, "phrases.xml"));
                Ok(Encoding.UTF8.GetString(raw).IndexOf("ありがとう") < 0 && Encoding.Unicode.GetString(raw).IndexOf("ありがとう") < 0, "保存ファイルは暗号化（平文なし）");

                Shot(b, "main-empty");

                AddTyped(b, "me", "こんにちは、今日は寒いですね");
                AddTyped(b, "you", "はい。お茶をください");
                AddTyped(b, "me", "わかりました。すぐ持ってきます");
                StrokeCollection sc = new StrokeCollection();
                StylusPointCollection pts = new StylusPointCollection();
                for (int i = 0; i <= 40; i++) pts.Add(new StylusPoint(40 + i * 8, 80 + 40 * Math.Sin(i / 4.0)));
                sc.Add(new Stroke(pts));
                b.TestInk.Strokes.Add(sc);
                b.TestShow("write-draw");
                Shot(b, "write-draw");
                InvokeSend(b);
                Ok(b.H.Count == 4 && b.H[3].Ink, "手書きを会話に追加 (" + b.H.Count + ")");
                Ok(Store.InkFiles().Length == 1, "手書きを ISF で保存");
                b.TestShow("none");
                Shot(b, "main-single");
                b.P.Layout = "face"; b.listen = "you"; b.partial = "それでは行ってき"; b.RenderAll();
                Shot(b, "main-face-listening");
                b.listen = null; b.partial = ""; b.P.Layout = "single"; b.RenderAll();
                foreach (string s in new string[] { "write-text", "write-phrase", "phrase-edit", "settings", "modal" }) { b.TestShow(s); Shot(b, s); }
                b.P.Size = 2; b.TestShow("none"); b.RenderAll(); Shot(b, "main-size-max"); b.P.Size = 1;

                Board b2 = new Board(Dispatcher.CurrentDispatcher);
                Ok(b2.H.Count == 4 && b2.H[1].Text == "はい。お茶をください", "会話を読み直せる");

                b2.H[0].T -= 3L * 86400000L; b2.P.Days = 1; b2.PurgeOld();
                Ok(b2.H.Count == 3, "保存期間 1 日で古い会話を消す (" + b2.H.Count + ")");
            }
            catch (Exception ex) { Ok(false, "例外: " + ex); }

            try
            {
                Installer.DesktopDir = System.IO.Path.Combine(outDir, "desktop");
                Directory.CreateDirectory(Installer.DesktopDir);
                string have = Installer.Install();
                Ok(have == null && File.Exists(Installer.Target) && File.Exists(Installer.Shortcut), "この PC に入れる（コピーとショートカット）" + (have ?? ""));
            }
            catch (Exception ex) { Ok(false, "この PC に入れる: " + ex.Message); }
            RecTest(outDir);
            log.AppendLine(fails == 0 ? "RESULT PASS" : "RESULT FAIL " + fails);
            File.WriteAllText(System.IO.Path.Combine(outDir, "selftest.txt"), log.ToString(), Encoding.UTF8);
            return fails == 0 ? 0 : 1;
        }

        static int CountPhrases(Board b) { int n = 0; foreach (Cat c in b.Ph) n += c.Items.Count; return n; }
        static void AddTyped(Board b, string who, string text)
        {
            b.listen = who; b.ear.OnFinal(text); b.listen = null;
        }
        static void InvokeSend(Board b)
        {
            MethodInfo m = typeof(Board).GetMethod("SendWrite", BindingFlags.NonPublic | BindingFlags.Instance);
            m.Invoke(b, null);
        }

        static void Shot(Board b, string name)
        {
            Size sz = new Size(1000, 720);
            b.Root.Measure(sz); b.Root.Arrange(new Rect(sz)); b.Root.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.SystemIdle, (Act)delegate { });
            b.Root.UpdateLayout();
            RenderTargetBitmap bmp = new RenderTargetBitmap(1000, 720, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(b.Root);
            PngBitmapEncoder enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using (FileStream fs = File.Create(System.IO.Path.Combine(Store.Dir, "..\\" + name + ".png"))) enc.Save(fs);
            log.AppendLine("PNG  " + name + ".png");
        }

        static void RecTest(string outDir)
        {
            RecognizerInfo ri = Ear.FindJa();
            log.AppendLine("認識器: " + (ri == null ? "なし" : ri.Name + " (" + ri.Culture + ")"));
            if (ri == null) { log.AppendLine("SKIP 声の認識（日本語の認識器なし）"); return; }
            string wav = System.IO.Path.Combine(outDir, "rectest.wav");
            using (SpeechSynthesizer s = new SpeechSynthesizer())
            {
                InstalledVoice ja = null;
                foreach (InstalledVoice v in s.GetInstalledVoices()) if (v.VoiceInfo.Culture.TwoLetterISOLanguageName == "ja") ja = v;
                if (ja == null) { log.AppendLine("SKIP 声の認識（日本語の声がなく、試験用の声を作れない）"); return; }
                s.SelectVoice(ja.VoiceInfo.Name);
                s.SetOutputToWaveFile(wav);
                s.Speak("お茶をください。");
                s.SetOutputToNull();
            }
            try
            {
                using (SpeechRecognitionEngine e = Ear.Create(ri))
                {
                    e.SetInputToWaveFile(wav);
                    RecognitionResult r = e.Recognize();
                    string t = r == null ? "" : r.Text;
                    Ok(t.IndexOf("お茶") >= 0, "声の認識（ファイル入力）: 「" + t + "」");
                }
            }
            catch (Exception ex) { Ok(false, "声の認識: " + ex.Message); }
        }
    }
}
