using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Original little diagram illustrations, not ROM sprites or external artwork.
    private sealed record GuideCard(string Section,string Title,string Subtitle,string Accent,string[] Picture);
    private static readonly GuideCard[] GuideCards =
    [
        new("Start","Make your first map","Start here, then learn the tools as you need them.","#EEC17D",["gggggggggg","gtttgggggg","gtgtgggwwg","gggppppwwg","gggpgggggg","gggpgggggg"]),
        new("Stamp","Place exact tiles","Choose a tile, sample a shape, or stamp details.","#78BEEA",["gggggggggg","gttgggppgg","gttgggppgg","gggggggggg","gppgttgggg","gppgttgggg"]),
        new("Paint","Draw a landscape","Brush paths, lakes, cliffs and vegetation.","#80D4A3",["gggggggggg","ggwwwwgggg","gwwwwwwggg","gwwwwwgggg","gggggpppgg","ggttgggppg"]),
        new("Build","Construct a place","Make buildings, bridges and regional structures.","#EBA781",["gggggggggg","ggggrrgggg","gggrrrrggg","ggrrrrrrgg","ggmoommmgg","ggmmommmgg"]),
        new("Generate","Make a world","Preview a field, village, dungeon or entire world.","#BCA4F3",["wwggttggww","wggtttgggw","gggpppgggg","gwwppggttg","wwgppggttg","wwggppgwww"]),
        new("Events","Bring a map to life","Add people, encounters, doors, secrets and events.","#F2C17D",["gggggggggg","ggogggoggg","gggggggggg","ggppppppgg","gggpggoggg","gggpgggggg"]),
        new("World","Connect the world","See neighboring maps and edit across borders.","#79C9DC",["ttggwgggtt","tgggwggttt","gpppwgpppg","gggpwppggg","ggggwgggww","ttggwggwww"]),
        new("Maps","Explore dungeons","Carve rooms, place doors, and see every floor.","#D3B195",["mmmmmmmmmm","mpppmppppm","mpppoppppm","mmommommmm","mppppppppm","mmmmmmmmmm"]),
        new("Campaign","Tell a story","Track quests, switches, variables and shared events.","#EFBA78",["..oo......","..oo.ppp..",".....p.p..","..oo.p.p..","..oo...oo.",".......oo."]),
        new("Enemies","Design an enemy","Duplicate, recolor, tune stats and preview behavior.","#EF8A94",["..........","..o....o..","...oooo...","...o..o...","..oo..oo..",".........."]),
        new("Attacks","Plan an encounter","Build readable windups, projectiles and recoveries.","#E5A0A8",["..........","...r......","..rrr..o..",".rrr..ooo.","..rrr..o..","...r......"]),
        new("Art","Create new artwork","Paint sprites, edit palettes and preview animations.","#A5A6ED",[".rrwwggtt.",".rrwwggtt.","..........","...ooo....","..o...o...","...ooo...."]),
        new("Database","Customize your game","Edit enemies, items, music and shared definitions.","#D4C692",[".oooooo...","..oooo....","..o..o....","..oooo....","..o..o....",".oooooo..."]),
        new("Testing","Play your adventure","Test a route, check your game and save when ready.","#87D39B",["..........","...o......","...ooo....","...ooooo..","...ooo....","...o......"])
    ];

    private sealed class GuideDiagram : Control
    {
        private readonly GuideCard _card;
        internal GuideDiagram(GuideCard card){_card=card;Height=72;IsHitTestVisible=false;ClipToBounds=true;}
        public override void Render(DrawingContext dc)
        {
            base.Render(dc);
            var picture=_card.Picture;
            double cell=Math.Floor(Math.Min(Bounds.Width/picture[0].Length,Bounds.Height/picture.Length));
            if(cell<1)return;
            double x0=(Bounds.Width-picture[0].Length*cell)/2,y0=(Bounds.Height-picture.Length*cell)/2;
            var colors=new Dictionary<char,IBrush>{{'.',Ui.Deep},{'g',Ui.Brush("#397655")},{'t',Ui.Brush("#225244")},{'w',Ui.Brush("#407DAD")},{'p',Ui.Brush("#C29B68")},{'r',Ui.Brush("#CB735E")},{'m',Ui.Brush("#776A8D")},{'o',Ui.Brush(_card.Accent)}};
            for(int y=0;y<picture.Length;y++)for(int x=0;x<picture[y].Length;x++)
            {
                var rect=new Rect(x0+x*cell,y0+y*cell,cell,cell);
                dc.DrawRectangle(colors[picture[y][x]],null,rect);
                if(picture[y][x]!='.')dc.DrawRectangle(null,new Pen(Ui.Brush("#24000000"),1),rect);
            }
        }
    }
    private static GuideCard CardFor(string section)=>GuideCards.FirstOrDefault(c=>c.Section==section);
    private static Control GuidePicture(GuideCard card,double height=72)=>new Border{
        Background=Ui.Deep,CornerRadius=new CornerRadius(7),Padding=new Thickness(8),Child=new GuideDiagram(card){Height=height}};
}
