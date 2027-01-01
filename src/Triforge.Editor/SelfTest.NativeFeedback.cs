using Avalonia;
using Triforge.Editor.Views;
using Triforge.Editor.Engine;
namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void NativeFeedbackTest(MainWindow w,string folder,Action<string> log)
    {
        var id=w.MakeField("Native brush feedback",0,48,32,44);
        var node=Find(w.Maps,MapKind.Field,id);w.Select(node);Pump(w.Open(node));w.SetLayer(EditLayer.Lower);w.SetAuthoringStyle(true);
        foreach(var brush in new[]{"Lake","Cliff"})
        {
            var edit=w.ShapePaint(brush);Pump(Task.Delay(150));var d=w.Shapes;Pump(d.Pending);d.Shape.SelectedIndex=1;
            void Rect(int x,int y,int xx,int yy,bool erase=false){d.CanvasMap.TestPress(new(x,y),erase);d.CanvasMap.TestDrag(new(xx,yy));d.CanvasMap.TestRelease(new(xx,yy));Pump(d.Pending);}
            if(brush=="Lake") {Rect(2,2,12,13);Rect(12,9,17,17);Rect(6,6,8,9,true);}
            else {Rect(22,2,39,5);Rect(37,5,43,11);Rect(33,10,40,15);Rect(28,14,35,20);Rect(23,19,31,23);}
            d.Shape.SelectedIndex=0;d._size.Value=5;
            if(brush=="Lake") {Rect(3,23,10,28);Rect(10,28,17,23);}
            else {Rect(36,21,43,28);Rect(43,28,45,23);}
            if(!d.ApplyButton.IsEnabled || d.Output.Count==0 || d.NewTiles.Count!=0 || d.Extra.Count!=0)throw new Exception(brush+" native fixture did not render");
            log($"{brush} seams: {d.NativeSeamsBefore} -> {d.NativeSeamsAfter}; {d.Output.Count} native tiles");
            SavePng(d.CanvasMap.Bitmap,Path.Combine(folder,brush+"-fixture.png"));
            File.WriteAllLines(Path.Combine(folder,brush+"-tiles.csv"),d.Output.OrderBy(k=>k.Key.Y).ThenBy(k=>k.Key.X).Select(k=>$"{k.Key.X},{k.Key.Y},{k.Value.Tile},"+string.Join(",",Enumerable.Range(0,4).Select(q=>w.TilesModel.Square(k.Value.Tile,q).ToString("X4")))));
            d.Close();Pump(edit);
        }
    }
}
