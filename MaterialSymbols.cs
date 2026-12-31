using System.Windows;
using System.Windows.Media;
using Color=System.Windows.Media.Color;
using Point=System.Windows.Point;
using Pen=System.Windows.Media.Pen;
using Brushes=System.Windows.Media.Brushes;
using Brush=System.Windows.Media.Brush;

namespace Poe2BuildSync;

// Original vector symbols for the offline examples and the time before game art is available.
internal static class MaterialSymbols
{
    internal static DrawingImage Draw(string name)
    {
        bool essence=name.Contains("Essence of "),omen=name.StartsWith("Omen of ");
        bool greater=name.StartsWith("Greater "),perfect=name.StartsWith("Perfect ");
        bool bone=name.EndsWith(" Jawbone") || name.EndsWith(" Collarbone") || name.EndsWith(" Rib");
        bool mark=name.EndsWith(" Iron") || name.EndsWith(" Gold") || name.EndsWith(" Hide");
        var hue=name switch
        {
            "Vaal Orb" => "#EC453E",
            "Well of Souls" => "#96DE72",
            "Reforging Bench" => "#8CC8DA",
            _ when bone => "#D9CCA2",
            _ when mark && name.EndsWith(" Iron") => "#C06952",
            _ when mark && name.EndsWith(" Hide") => "#BE8154",
            _ when name.Contains("Body") => "#E15E65",
            _ when name.Contains("Mind") => "#5C9DEE",
            _ when essence => "#8FCC9F",
            _ when omen && name.Contains("Dextral") => "#5ABACB",
            _ when omen && name.Contains("Sinistral") => "#C877D4",
            _ when omen => "#9C99ED",
            _ when name.Contains("Chaos") => "#D08A52",
            _ when name.Contains("Annulment") => "#86D5C9",
            _ when name.Contains("Regal") => "#79A8F0",
            _ when name.Contains("Transmutation") => "#5D96CA",
            _ when name.Contains("Augmentation") => "#5FB9ED",
            _ => "#EDBB62"
        };
        var color=(Color)System.Windows.Media.ColorConverter.ConvertFromString(hue);
        var tint=new SolidColorBrush(color);
        var shine=new SolidColorBrush(Color.FromArgb(202,255,247,218));
        var shadow=new SolidColorBrush(Color.FromArgb(182,29,17,26));
        var gem=new RadialGradientBrush
        {
            GradientOrigin=new(.3,.18), RadiusX=.7,RadiusY=.8,
            GradientStops={new(Colors.White,0),new(color,.34),new(color*.44f,.83),new(color,1)}
        };
        var group=new DrawingGroup();
        using (var c=group.Open())
        {
            c.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,44,44));
            void Shape(string path,Brush? fill,Brush? edge=null,double width=1) =>
                c.DrawGeometry(fill,edge==null ? null : new Pen(edge,width),Geometry.Parse(path));
            if (name=="Well of Souls")
            {
                Shape("M21 2 Q40 17 36 29 Q33 42 21 41 Q6 42 7 28 Q7 19 17 12 L16 22 Q25 15 21 2Z",gem,tint);
                Shape("M22 18 Q34 31 22 38 Q12 34 22 18Z",shadow,shine);
            }
            else if (bone)
            {
                Shape("M6 17 Q0 10 8 8 Q13 1 17 9 L16 13 Q20 25 31 27 Q39 24 40 31 Q42 37 36 36 Q34 44 26 39 L26 34 Q13 29 10 17Z",gem,shine);
                Shape("M10 15 Q15 27 30 32 L27 34 Q14 29 10 17Z",shadow);
            }
            else if (mark || name=="Reforging Bench")
            {
                Shape("M2 14 L41 14 Q40 23 30 24 L28 31 35 36 35 39 9 39 9 36 16 31 14 24 Q4 23 2 14Z",gem,shine);
                Shape("M11 18 H34 L25 23 22 31 18 23Z",shadow);
                Shape("M22 1 L24 7 30 9 24 11 22 16 20 11 14 9 20 7Z",tint,shine);
            }
            else if (essence)
            {
                Shape("M7 35 L3 18 12 23 10 8 21 16 26 5 35 17 42 13 38 31 25 41Z",gem,tint);
                Shape("M21 39 L10 23 17 11 23 2 32 19 29 32Z",gem,shine);
                Shape("M23 3L23 24 11 22 20 31 21 38 29 26 23 24 32 19Z",shadow);
                Shape("M8 32L18 17 29 15 38 22 30 33 16 35Z",null,shine,1.3);
                Shape("M17 25L22 18 27 24 22 31Z",tint,shine);
                Shape("M20 24L22 20 23 24 22 28Z",Brushes.White);
            }
            else if (omen)
            {
                Shape("M22 1Q22 10 36 13L41 20Q31 20 33 31L20 42Q22 35 9 31L3 22Q14 19 11 11Z",gem,tint);
                Shape("M5 22Q21 2 39 22Q21 40 5 22Z",shadow,shine,1.3);
                c.DrawEllipse(gem,new Pen(tint,1),new Point(22,22),8,8);
                Shape("M22 14L25 22 22 30 19 22Z",shadow);
                Shape("M15 17L18 20 22 18 19 22 20 26 16 23 12 24 15 21Z",Brushes.White);
            }
            else
            {
                c.DrawEllipse(gem,new Pen(tint,1.2),new Point(21,22),17.5,18.5);
                Shape("M7 18L11 7 19 4 29 6 36 15 38 24 32 33 27 22 22 36 11 33 4 21Z",null,shine);
                Shape("M5 23Q12 32 20 32Q32 31 38 19L35 29 26 39 15 38Z",shadow);
                if (name=="Vaal Orb")
                {
                    Shape("M6 14 L15 21 21 9 28 21 36 14 30 31 21 38 12 31Z",shadow,shine);
                    Shape("M21 15 L26 25 21 32 16 25Z",gem,shine);
                }
                else if (name.Contains("Chaos"))
                {
                    Shape("M10 15L19 19 17 23 11 21Z M32 15L23 19 25 23 31 21Z M21 21L24 27 18 27Z M13 28L21 30 29 28 25 34 17 34Z",shadow,shine,.7);
                }
                else if (name.Contains("Annulment"))
                {
                    c.DrawEllipse(shadow,new Pen(shine,2),new Point(21,22),10,10);
                    c.DrawEllipse(gem,null,new Point(21,22),5,5);
                }
                else
                {
                    Shape("M11 12L17 16 21 8 25 16 32 12 29 23 21 32 13 23Z",shadow,shine,1.2);
                    Shape("M21 14L25 21 21 28 17 21Z",gem,shine);
                }
                Shape("M10 5L12 10 18 11 12 13 11 18 9 13 4 12 9 10Z",Brushes.White);
            }
            int grade=perfect || greater && essence ? 3 : greater || essence && !name.StartsWith("Lesser ") ? 2 : 0;
            if (name.StartsWith("Ancient ") || name is "Sovereign Iron" or "Eternal Gold" or "Undying Hide") grade=3;
            if (name is "Sanguine Iron" or "Auric Gold" or "Incurable Hide") grade=2;
            if (grade!=0)
            {
                for (int i=0;i<grade;i++)
                {
                    var from=new Point(39-i*4,30);
                    var to=new Point(39-i*4,40);
                    c.DrawLine(new Pen(Brushes.Black,3.8),from,to);
                    c.DrawLine(new Pen(Brushes.White,2),from,to);
                }
            }
        }
        var result=new DrawingImage(group);
        result.Freeze();
        return result;
    }
}
