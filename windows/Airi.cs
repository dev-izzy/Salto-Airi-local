using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Diagnostics;

namespace Salto {
    static class Art {
        public static Stream Asset(string name) {return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);}
        public static object Xaml(string name) {using(var s=Asset(name)) return XamlReader.Load(s);}
        public static readonly BitmapSource[] Poses=Load();
        static BitmapSource[] Load() {
            using(var s=Asset("Airi.png")) {
                var png=new BitmapImage();
                png.BeginInit();
                png.CacheOption=BitmapCacheOption.OnLoad;
                png.DecodePixelWidth=960;
                png.StreamSource=s;
                png.EndInit();png.Freeze();
                var boxes=new[]{new Int32Rect(26,1,570,584),new Int32Rect(635,40,615,566),
                    new Int32Rect(110,631,432,623),new Int32Rect(702,652,500,599)};
                var poses=new BitmapSource[4];
                for(int i=0;i<4;i++) {
                    var b=boxes[i];
                    var source=new CroppedBitmap(png,new Int32Rect(b.X*png.PixelWidth/1254,b.Y*png.PixelHeight/1254,b.Width*png.PixelWidth/1254,b.Height*png.PixelHeight/1254));
                    source.Freeze(); poses[i]=source;
                }
                return poses;
            }
        }
        public static SolidColorBrush Color(string hex) {
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;
        }
        public static DoubleAnimation Motion(double to,int ms) {
            return new DoubleAnimation(to,TimeSpan.FromMilliseconds(ms)) { EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut} };
        }
    }

    // Layered no-activate window. The UIA target and fingertip share screen coordinates.
    partial class Airi : Window {
        readonly Image sprite=new Image {Stretch=Stretch.Uniform,RenderTransformOrigin=new Point(.5,.5)};
        readonly Ellipse glow=new Ellipse {Width=16,Height=16,Stroke=Brushes.Cyan,StrokeThickness=2,Fill=Art.Color("#453DEAFF"),
            VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Left};
        readonly TranslateTransform drift=new TranslateTransform();
        readonly Grid layer=new Grid{Margin=new Thickness(0,8,0,8)};
        readonly TextBlock tip=new TextBlock{FontSize=12,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,MaxHeight=34};
        readonly Border bubble=new Border {CornerRadius=new CornerRadius(13),BorderBrush=Art.Color("#976AC5FF"),BorderThickness=new Thickness(1),Background=Art.Color("#ED0B2D55"),Padding=new Thickness(6,3,6,4),VerticalAlignment=VerticalAlignment.Top};
        readonly Stopwatch clock=new Stopwatch();
        Point start,end;
        bool reduced;
        double duration;
        public static Rect Area(Point p){
            var matrix=VisualTreeHelper.GetDpi(Application.Current.MainWindow);
            var a=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)(p.X*matrix.DpiScaleX),(int)(p.Y*matrix.DpiScaleY))).WorkingArea;
            return new Rect(a.Left/matrix.DpiScaleX,a.Top/matrix.DpiScaleY,a.Width/matrix.DpiScaleX,a.Height/matrix.DpiScaleY);
        }
        public Airi() {
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
            ShowInTaskbar=false;ShowActivated=false;Focusable=false;Topmost=true;IsHitTestVisible=false;
            Background=Brushes.Transparent;Title="Airi";
            layer.Children.Add(glow);layer.Children.Add(sprite);
            layer.RenderTransform=drift;
            var host=new Grid();host.Children.Add(layer);
            bubble.Child=tip;host.Children.Add(bubble);
            Content=host;
            SourceInitialized+=delegate {
                var h=new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h,-20,Native.GetWindowLong(h,-20)|0x20|0x08000000|0x80);
            };
        }
        Window balloon;TextBlock speech;DispatcherTimer fade;
        public void Balloon(string text,int seconds){
            if(balloon==null){
                speech=new TextBlock{FontSize=14,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,MaxWidth=240};
                balloon=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ShowInTaskbar=false,ShowActivated=false,Topmost=true,IsHitTestVisible=false,SizeToContent=SizeToContent.WidthAndHeight,
                    Content=new Border{CornerRadius=new CornerRadius(14),Background=Art.Color("#F00B2D55"),BorderBrush=Art.Color("#976AC5FF"),BorderThickness=new Thickness(1),Padding=new Thickness(12,8,12,8),Child=speech}};
                fade=new DispatcherTimer();fade.Tick+=delegate{fade.Stop();balloon.Hide();};
            }
            speech.Text=Text.Short(text,220);
            balloon.Show();balloon.UpdateLayout();
            var area=SystemParameters.WorkArea;
            double x=end.X-balloon.ActualWidth;if(x<area.Left)x=end.X+Width;
            balloon.Left=Math.Max(area.Left,Math.Min(x,area.Right-balloon.ActualWidth));
            balloon.Top=Math.Max(area.Top,end.Y+30);
            fade.Stop();fade.Interval=TimeSpan.FromSeconds(seconds);fade.Start();
        }
        void StopFlight(){CompositionTarget.Rendering-=MoveFrame;}
        void MoveFrame(object sender,EventArgs args) {
                double t=Math.Min(1,clock.Elapsed.TotalMilliseconds/duration);
                double f=t*t*(3-2*t);
                Left=start.X+(end.X-start.X)*f;Top=start.Y+(end.Y-start.Y)*f;
                if(t>=1) StopFlight();
        }
        public void Place(Settings settings,Point p,int pose,string text="",bool? preferLeft=null) {
            StopFlight();
            if(!settings.ShowAiri){Rest();return;}
            StopTyping();
            reduced=settings.Reduce||settings.Economy;
            duration=34000.0/settings.Speed;
            var v=Area(p);
            double w=preferLeft.HasValue?Math.Min(settings.Size,124):settings.Size;
            Width=w;Height=w+62;
            layer.Margin=new Thickness(0,54,0,8);
            bubble.BeginAnimation(OpacityProperty,null);
            tip.Text=Text.Short(text,32);
            bubble.Visibility=Visibility.Collapsed;
            bool pointing=pose==1;
            bool flip=pointing && (preferLeft??(p.X+w>v.Right));
            if(preferLeft.HasValue && p.X-w<v.Left) flip=false;
            if(preferLeft.HasValue && p.X+w>v.Right) flip=true;
            sprite.RenderTransform=new ScaleTransform(flip?-1:1,1);
            sprite.Source=Art.Poses[pose];
            double x=pointing?p.X-(flip ? .972 : .028)*w:p.X-w/2;
            double y=(pointing?p.Y-.405*w-8:p.Y-w/2-8)-46;
            if(!pointing){x=Math.Max(v.Left,Math.Min(x,v.Right-w));y=Math.Max(v.Top,Math.Min(y,v.Bottom-Height));}
            glow.Visibility=pointing?Visibility.Visible:Visibility.Collapsed;
            glow.Margin=new Thickness(p.X-x-8,p.Y-y-62,0,0);
            end=new Point(x,y);
            drift.BeginAnimation(TranslateTransform.YProperty,null);
            if(reduced || !IsVisible) {Left=x;Top=y;}
            else {start=new Point(Left,Top);clock.Restart();CompositionTarget.Rendering+=MoveFrame;}
            if(!reduced) {
                var breathe=new DoubleAnimation(1,0.35,TimeSpan.FromMilliseconds(750)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever};
                glow.BeginAnimation(OpacityProperty,pointing?breathe:null);
                if(!pointing) drift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-4,4,TimeSpan.FromMilliseconds(1500)){
                    EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
            } else glow.BeginAnimation(OpacityProperty,null);
            if(!IsVisible) Show();
            if(!String.IsNullOrEmpty(text))Balloon(text,3);
        }
        public void React(bool success,bool simple){
            if(!IsVisible||simple)return;
            bubble.Visibility=Visibility.Visible;
            tip.Text=success?"✓":"Confira os detalhes";
            var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(350)){BeginTime=TimeSpan.FromMilliseconds(1300)};
            bubble.BeginAnimation(OpacityProperty,fade);
            if(success){
                var bounce=new DoubleAnimation(0,-9,TimeSpan.FromMilliseconds(180)){AutoReverse=true,EasingFunction=new SineEase()};
                sprite.RenderTransform=new TranslateTransform();
                sprite.RenderTransform.BeginAnimation(TranslateTransform.YProperty,bounce);
            }
        }
        public void Rest(){if(balloon!=null)balloon.Hide();StopTyping();StopFlight();drift.BeginAnimation(TranslateTransform.YProperty,null);glow.BeginAnimation(OpacityProperty,null);Hide();}
    }
}
