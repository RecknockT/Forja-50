using System.Windows;
using System.Windows.Media;
using static System.Math;

namespace MiIALocal.Desktop;

internal enum CompanionKind { Fox, Cat, Owl, Axolotl }

internal abstract class CompanionDrawing
{
    internal abstract DrawingImage Image { get; }
    internal abstract void Pose(double t, double sleep, double alert, double jump, double thought, double speech, double blink);
    internal static CompanionDrawing Create(CompanionKind kind) => kind == CompanionKind.Fox ? new FoxDrawing() : new StudioPet(kind);
}

// Ilustraciones vectoriales. Se comparten las formas y pinceles entre fotogramas.
internal sealed class StudioPet : CompanionDrawing
{
    private readonly CompanionKind kind;
    private readonly DrawingGroup scene = new();
    internal override DrawingImage Image { get; }
    private static readonly Dictionary<string, Geometry> Shapes = new();
    private static readonly Dictionary<string, Brush> ColorsByName = new();
    private static Brush Paint(string name)
    {
        if (ColorsByName.TryGetValue(name, out var cached)) return cached;
        var stops = name.Split('/');
        Color ColorAt(int i) => (Color)ColorConverter.ConvertFromString("#" + stops[i]);
        Brush brush = stops.Length == 1 ? new SolidColorBrush(ColorAt(0)) :
            new RadialGradientBrush(ColorAt(0),ColorAt(1)) { Center = new(.38,.27), GradientOrigin = new(.31,.18), RadiusX = .76, RadiusY = .78 };
        brush.Freeze();
        return ColorsByName[name] = brush;
    }

    internal StudioPet(CompanionKind animal)
    {
        kind = animal;
        Image = new(scene);
        Pose(0,0,0,0,0,0,0);
    }

    internal override void Pose(double t, double sleep, double alert, double jump, double thought, double speech, double blink)
    {
        using var d = scene.Open();
        const string ink = "19182E", ivory = "FFFDF6/E8D5B4", mint = "91FFE3", dark = "363854/111425";
        var cat = kind == CompanionKind.Cat;
        var owl = kind == CompanionKind.Owl;
        var coat = cat ? "8985C5/39325F" : owl ? "5BDBD2/206174" : "FFE3E9/EF80AB";
        var trim = cat ? "FFE798/EC8950" : owl ? "FFF199/EA8841" : "FFD1D5/DE3967";
        var light = cat ? mint : owl ? "FFD366" : "FF91AB";
        var breath = Sin(t * 2.5);
        var closed = Max(sleep,blink);
        var wave = Sin(t * 3.4);
        var mouth = speech * (.55 + .45 * Sin(25*t));
        Pen Outline(string color, double thickness) => new(Paint(color),thickness)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        void Ellipse(double x, double y, double w, double h, string color, double edge = 0) =>
            d.DrawEllipse(Paint(color),edge > 0 ? Outline(ink,edge) : null,new(x,y),w,h);
        void Path(string path, string color, double edge = 0)
        {
            if (!Shapes.TryGetValue(path, out var shape))
            {
                shape = Geometry.Parse(path); shape.Freeze(); Shapes.Add(path, shape);
            }
            d.DrawGeometry(Paint(color),edge > 0 ? Outline(ink,edge) : null,shape);
        }
        void Stroke(double x, double y, double u, double v, string color, double width) =>
            d.DrawLine(Outline(color,width),new(x,y),new(u,v));
        void Mirror(int side) => d.PushTransform(new ScaleTransform(side,1,100,0));
        d.DrawRectangle(Brushes.Transparent,null,new Rect(-8,-10,216,222));
        d.PushTransform(new TranslateTransform(0,-20*jump));
        d.PushTransform(new ScaleTransform(1,1+.012*breath-.07*sleep,100,196));
        if (!owl)
        {
            d.PushTransform(new RotateTransform(9*wave*(1-sleep)+8*sleep,132,165));
            if (cat)
            {
                Path("M124 169 C174 175 146 111 177 115 C203 118 176 191 126 182 Z",coat,3);
                Path("M161 135 Q174 141 185 137 Q187 129 185 124 Q171 128 166 123 Z",trim);
            }
            else Path("M120 163 Q166 155 174 120 Q198 179 122 180 Z",trim,3);
            d.Pop();
        }
        Ellipse(100,150,owl ? 46 : 40,42,coat,3);
        Ellipse(100,154,30,33,owl ? ivory : dark,2);
        foreach(int side in new[]{1,-1})
        {
            Mirror(side);
            Ellipse(77,185,19,10,owl ? trim : coat,2.6);
            Stroke(69,183,68,188,ink,2); Stroke(77,183,77,188,ink,2);
            d.PushTransform(new RotateTransform((side == 1 ? 12*wave+40*alert : 4*wave)-6*sleep,62,128));
            if (owl)
            {
                Path("M67 122 Q37 124 43 174 Q68 174 74 135 Z",coat,2.8);
                Path("M48 150 L53 157 60 149 64 153 58 161 51 162 Z","7AD8C6");
            }
            else
            {
                Ellipse(58,150,12,23,coat,2.6);
                Ellipse(57,164,13,12,cat ? dark : coat,2);
                Ellipse(57,165,6,5,trim);
            }
            d.Pop(); d.Pop();
        }
        Ellipse(100,150,15,15,dark,1.7);
        Path("M94 141 H108 V145 H99 V149 H106 V153 H99 V160 H94 Z",light);
        Path("M63 108 Q93 128 139 109 L135 128 Q100 145 65 126 Z",trim,2.6);
        d.PushTransform(new TranslateTransform(0,11*sleep-1.5*breath));
        d.PushTransform(new RotateTransform((-12+2*Sin(4*t))*thought+8*sleep+2*jump,100,110));
        foreach(int side in new[]{1,-1})
        {
            Mirror(side);
            d.PushTransform(new RotateTransform(13*alert-14*sleep+2*side*wave,53,70));
            if (cat)
            {
                Path("M36 79 Q23 18 37 22 Q67 30 83 54 Z",coat,3);
                Path("M41 59 L38 32 Q61 41 65 51 Z","FFBBA1/DF6BA3");
            }
            else if (owl)
                Path("M57 73 Q34 60 28 25 Q42 37 74 37 L96 61 Z",coat,3);
            else
            {
                for (int n=-1;n<=1;n++)
                {
                    d.PushTransform(new RotateTransform(n*38+wave*5,50,81));
                    Ellipse(31,81,25,10,trim,2.3);
                    Stroke(16,81,38,81,"FFD3D4",3);
                    d.Pop();
                }
            }
            d.Pop(); d.Pop();
        }
        Ellipse(100,82,owl ? 65 : 68,46,coat,3);
        if (owl)
        {
            foreach(int s in new[]{1,-1})
            {
                Mirror(s);
                Ellipse(72,82,35,36,ivory,2);
                Ellipse(72,83,26,27,trim,2);
                Ellipse(72,83,21,22,dark);
                d.Pop();
            }
            Path("M70 40 Q100 39 130 40 Q110 49 100 66 Q90 49 70 40",coat);
        }
        else
        {
            Ellipse(100,85,58,35,dark,2);
            Path("M54 70 Q77 42 131 59 Q76 52 54 75 Z","8186AC");
            if(cat) Path("M98 39 Q87 49 104 54 Q86 57 87 46 Q89 40 98 39",trim);
        }
        foreach(int side in new[]{1,-1})
        {
            Mirror(side);
            var h = (owl ? 15 : 12)*(1-closed)+1.6;
            Ellipse(73,83,owl ? 13 : 8,h,light);
            if(owl && closed<.6) Ellipse(73,83,8,Max(1,h-4),ink);
            if(closed<.4) Ellipse(70,77,2.9,3,"FFFFFF");
            if(cat)
            {
                Stroke(48,91,26,87,"E0D4FF",2.2);
                Stroke(48,97,28,101,"E0D4FF",2.2);
            }
            else if(!owl) Ellipse(61,99,7,3,"F77596");
            d.Pop();
        }
        if(owl)
        {
            Ellipse(100,103+mouth*4,7,4+mouth*4,ink);
            Path("M89 96 Q100 85 111 96 L100 107 Z",trim,2);
        }
        else
        {
            Ellipse(100,101,7,1.7+mouth*6,light);
            if(cat)Path("M94 91 Q100 88 106 91 L100 96 Z",trim);
        }
        d.Pop();d.Pop();d.Pop();d.Pop();
        if(sleep>0)
        {
            d.PushOpacity(sleep);
            for(int i=0;i<2;i++)
            {
                double x=150+i*16,y=40-i*18+2*breath;
                Stroke(x,y,x+10,y,light,3); Stroke(x+10,y,x,y+10,light,3); Stroke(x,y+10,x+10,y+10,light,3);
            }
            d.Pop();
        }
    }
}
