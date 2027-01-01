using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brushes=System.Windows.Media.Brushes;
using Color=System.Windows.Media.Color;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

namespace Poe2BuildSync.Loot;

internal static class Badges
{
    private static readonly SolidColorBrush Back=new(Color.FromArgb(240,15,14,12));
    private static readonly SolidColorBrush Gold=new(Color.FromRgb(255,215,145));
    private static readonly SolidColorBrush Green=new(Color.FromRgb(145,247,172));

    internal static Border StashCell(double width,decimal? value,bool show,bool diagram,bool fresh,
        VerticalAlignment position=VerticalAlignment.Bottom)
    {
        var box=new Border {Width=width,Height=width,Background=diagram?Back:Brushes.Transparent,
            BorderBrush=show?Brushes.DimGray:Gold,BorderThickness=new Thickness(!show?2:diagram?1:0)};
        if(!show) return box;
        var text=new TextBlock {Text=PriceBook.Short(value),Foreground=value==null?Brushes.LightGray:fresh?Gold:Brushes.Salmon,
            FontWeight=FontWeights.SemiBold,FontSize=18};
        box.Child=new Border {Background=Back,Padding=new Thickness(2,1,2,1),
            VerticalAlignment=diagram?VerticalAlignment.Center:position,
            HorizontalAlignment=diagram?HorizontalAlignment.Center:HorizontalAlignment.Left,
            Child=new Viewbox {Width=width*(diagram?.9:.73),Height=width*(diagram?.5:.31),Child=text}};
        return box;
    }
    internal static void Draw(Canvas canvas,LootView view)
    {
        canvas.Children.Clear();
        var book=view.Book;
        if(view.IsGems)
        {
            double size=canvas.Height*64/1440;
            void Mark(System.Drawing.Point center,decimal? value,bool fresh)
            {
                var badge=StashCell(size,value,true,false,fresh,VerticalAlignment.Top);
                Canvas.SetLeft(badge,Math.Max(0,center.X-size*.47));
                Canvas.SetTop(badge,center.Y-size*.47);
                canvas.Children.Add(badge);
            }
            foreach(var group in view.VisibleGems.GroupBy(g=>g.Name))
            {
                var price=book.Price(group.Key);
                foreach(var hit in group)
                    if(!view.Checks.Any(q=>q.Anchor==hit.Center))
                        Mark(hit.Center,price,book.Fresh);
            }
            foreach(var quote in view.Checks.Reverse())
            {
                if(quote.Anchor is not {} p) continue;
                var price=quote.Value(book).Price;
                Mark(p,price,quote.Trade!=null || book.Fresh);
            }
            return;
        }
        if(!view.IsRewards)
        {
            foreach(var slot in view.GridLayout.Slots)
            {
                var cell=view.GridLayout.Cell(slot,(int)canvas.Height);
                var badge=StashCell(cell.Width,book.Price(slot.Name),view.Confirmed,false,book.Fresh);
                Canvas.SetLeft(badge,cell.X);
                Canvas.SetTop(badge,cell.Y);
                canvas.Children.Add(badge);
            }
            return;
        }
        var best=Rewards.Best(view.Stacks,book);
        foreach(var row in view.Stacks.Where(s=>s.Source.Height>0))
        {
            var total=row.Total(book);
            bool high=total!=null && total==best;
            var ink=high?Green:book.Fresh?Gold:Brushes.Salmon;
            var label=new Border {Background=Back,BorderThickness=new Thickness(3,0,0,0),BorderBrush=ink,
                Padding=new Thickness(5,2,5,2),Height=row.Source.Height,Width=canvas.Height*.084,
                Child=new Viewbox{Child=new TextBlock{Text=(high?"◆ ":"")+PriceBook.Short(total)+" "+book.Currency,
                    FontWeight=FontWeights.SemiBold,Foreground=ink}}};
            Canvas.SetLeft(label,canvas.Height*.525);
            Canvas.SetTop(label,row.Source.Y);
            canvas.Children.Add(label);
        }
    }
}
