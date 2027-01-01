using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // These are deliberately schematic, disposable exercises. They never use or change the
    // active project's maps, artwork, journal, saves, or player data.
    private sealed record LabStep(string Prompt, string Action, string Alternative, string Result, string[] Cells);
    private sealed record LabLesson(string Section, string Title, string Purpose, params LabStep[] Steps);
    private static readonly LabLesson[] Labs =
    [
        new("Start","Your workspace","Start small. Keep the map visible, then choose the workflow for the job.",
            new("You need to place one exact tile.","Stamp","Generate","Stamp is for precise detail; the other tools are optional.",["Tiles","▦","Map","·","·","·"]),
            new("The tiles panel takes too much map space.","Resize or dock left","Zoom the map","Resize the dock, choose Panels for layout, or use Map focus.",["Tiles","Map","·","·","·","·"]),
            new("You want to see how the map plays.","Test play (F9)","Save only","Test play uses applied edits, even before saving.",["Map","▶","Start","·","·","·"])),
        new("Stamp","Exact tiles and reusable stamps","Build a detail from native tiles, without committing to your real map.",
            new("Choose the tile for an exact detail.","Choose tile","Generate field","Select a tile or drag across a block in the native library.",["▦","▦","⌖","·","·","·"]),
            new("Stamp onto an empty cell on the active tile layer.","Stamp at target","Place event","A stamp changes the active tile layer, not the event layer.",["▦","▦","▦","·","·","·"]),
            new("You want to borrow nearby tiles.","Right-drag sample","Right-click actions","Plain right-drag samples; Ctrl/Shift + right-click opens actions.",["▦","⌜","⌝","·","⌞","⌟"]),
            new("Move a reusable shape off-map.","Scratch canvas","Delete map","Scratch is a workbench. Use brush returns its selection to Stamp.",["Scratch","▦","▦","Map","·","·"])),
        new("Paint","Paint terrain instead of tiles","Choose a native or expanded look before drawing a connected landscape.",
            new("Keep only tiles from the original game.","Vanilla","Expanded","Vanilla reuses native tiles. Expanded permits new blends and regional artwork.",["Grass","·","·","·","·","·"]),
            new("Draw a whole pond, not each border tile.","Lake brush","Pencil stamp","A lake brush handles its connected water and banks.",["Grass","≈","≈","·","≈","≈"]),
            new("You want to make a higher ridge.","Hills & ramps","Random tiles","Raise or lower relative heights; open cliffs at a map edge and add walkable ramps.",["▲","▲","▲","·","↗","·"]),
            new("Keep the result, then try reversing it.","Apply / Undo","Save immediately","Apply commits the preview; Ctrl+Z reverses it. Save is a separate choice.",["✓","↶","↷","·","·","·"])),
        new("Build","Build a playable structure","Use whole buildings or native parts rather than laying every wall tile.",
            new("Start with a house on open land.","House","Lake","Choose Build > Buildings, then click or drag the footprint.",["·","⌂","·","·","▯","·"]),
            new("You want a longer wall.","Pieces","Place enemy","Native pieces let you paint repeatable spans and corners.",["╔","═","╗","║","▯","║"]),
            new("Your doorway should lead somewhere.","Open interior","Paint grass","Check the generated or linked interior and its entrance in play.",["⌂","→","Room","·","·","·"])),
        new("Generate","Preview, refine, then apply","Generate provides editable starting points, not a replacement for hand-drawing.",
            new("Create a landscape across the current field.","Terrain","Stamp","Wilderness is for an area; Terrain is for a field; World is for connected maps.",["♧","≈","▲","·","·","·"]),
            new("You want a different arrangement with the same idea.","Change seed / preview","Save project","Inspect the preview and keep the features you like before rerolling.",["▲","♧","≈","≈","·","♧"]),
            new("The preview is not right yet.","Cancel","Apply","Cancel leaves the map unchanged. Apply makes an undoable edit.",["Grass","·","·","·","·","·"])),
        new("World","Edit across map borders","See neighboring maps, navigate and paint across the whole world.",
            new("See how two areas connect.","World Overview","Database","World Overview frames connected maps.",["A","║","B","C","║","D"]),
            new("Continue a path across their seam.","Stamp / All visible maps","Open database","Choose a native stamp or map brush before painting across borders.",["A","═","B","C","║","D"]),
            new("Return to a single map.","Double-click a map","Generate world","Open a map to detail individual tiles and events.",["·","B","·","·","·","·"])),
        new("Maps","Rooms, doors and dungeon overview","Use the dungeon as a connected space, not isolated rectangles.",
            new("See the layout of your dungeon.","Dungeon Overview","World terrain","Choose a floor or All floors; click a room to edit it.",["Room","↔","Room","·","↕","·"]),
            new("Make a passage between rooms.","Link the door","Paint water","Check the destination and both arrival points.",["Room","→","Room","·","·","·"]),
            new("Check that the player can get through.","Test play","Only inspect art","Check entrances, stairs, locks and return routes.",["▶","→","✓","·","·","·"])),
        new("Events","Place, select and script events","Use the map-event list and visual placement toolbar to bring maps to life.",
            new("Choose an enemy to place once.","Enemies","Stamp assets","Search the thumbnail grid; click a card to arm placement.",["·","♟","·","·","·","·"]),
            new("Select the event without cloning it.","Select (S)","Repeat placement","Repeat is optional. After one placement Select returns by default.",["·","⌖","·","·","·","·"]),
            new("Add dialogue or conditions.","Double-click event","Paint path","Open its pages, conditions, trigger and commands. Last matching page is active.",["Page 1","Talk","Page 2","Switch","→","✓"])),
        new("Campaign","Progress, state and shared events","Use conditions to connect quests across maps.",
            new("Remember that a chest was opened.","Self switch A","Change map art","Self switches belong to one event; global switches connect many maps.",["Chest","A:on","·","·","·","·"]),
            new("Have another map react to the quest.","Global switch","Copy tile","Set a named flag in one event; require it on another event page.",["Map A","Flag","Map B","·","→","✓"]),
            new("Reuse an identical sequence.","Shared event","Duplicate every page","Call a shared event from the command list, so changes happen in one definition.",["Event A","Call","Shared","Event B","Call","Shared"])),
        new("Enemies","Create an enemy variant","Preserve the original creature while customizing a new one.",
            new("Change the enemy without changing its base definition.","Duplicate","Edit shared original","Duplicate into Enemy Studio; a variant can have its own look and stats.",["Base","→","Variant","·","·","·"]),
            new("Make it faster and recolor it.","Stats / palette","Map tint","Adjust its stats, independent palette and animation preview.",["Base","→","Variant","HP","Speed","Hue"]),
            new("Check the variant in play.","Place and test","Save art only","Use Place events to choose the variant and test actual gameplay.",["♟","→","▶","·","·","✓"])),
        new("Attacks","Plan a readable encounter","Build readable phases around native movement and behavior.",
            new("Keep the enemy's ordinary behavior.","Keep native AI","Replace native AI","Layer scripted attacks over its native behavior unless replacing it deliberately.",["Walk","→","Windup","·","·","·"]),
            new("Give the player a chance to react.","Windup / attack / recovery","Instant hit","Preview timing, attack range, projectiles and recovery before testing.",["Windup","Slash","Recover","·","·","·"]),
            new("Check movement and animations in game.","Test the encounter","Only preview","A designer preview is not a substitute for playtesting.",["♟","→","▶","·","·","✓"])),
        new("Art","Edit artwork safely","Understand shared game art versus independent art before committing.",
            new("Give one enemy a new look.","Make its own look","Edit shared sheet","Independent art avoids recoloring other sprites using the same original picture.",["Base","→","Own","·","·","·"]),
            new("Choose a pose and movement.","Animation preview","Save one frame","Review directional and stepping animation frames and their palette.",["Idle","Walk","Step","·","·","·"]),
            new("Compare actual in-game appearance.","Test play","Only preview","Check color, transparency, movement and layering in the game.",["Art","→","▶","·","·","✓"])),
        new("Database","Shared items, enemies and resources","The database stores definitions; the map stores instances.",
            new("Change what a custom item does.","Item definition","Map stamp","Open Items, duplicate or create one, then edit its use behavior and appearance.",["Item","Use","Effect","·","·","·"]),
            new("Preview an item's effect.","Try item","Save only","Test the full use sequence and check costs, conditions and visuals.",["Item","→","▶","·","·","·"]),
            new("Give the item to the player.","Event reward","Paint item tile","Choose an event or chest reward using the item definition.",["Chest","→","Item","·","·","✓"])),
        new("Testing","Make a playable loop","Test one part at a time before saving or sharing.",
            new("Try the edits you have applied.","Test play F9","Save as only","Test play starts a game with applied changes.",["Start","→","▶","·","·","·"]),
            new("Find an inaccessible entrance.","Check route both ways","Change colors","Check collision, links and event conditions in actual play.",["A","↔","B","·","·","·"]),
            new("Keep the verified project.","Ctrl+S","Cancel preview","Save after reviewing the applied edits. Share separately.",["✓","Save","Project","·","·","·"])),
    ];
    private readonly HashSet<string> _completedLabs = new();
    private Window _labWindow;

    private void OpenLearningLab(string section=null)
    {
        if(_labWindow is { IsVisible:true }) { _labWindow.Activate(); return; }
        var choice=new ComboBox { Name="LabChoice", ItemsSource=Labs.Select(l=>l.Section+"  •  "+l.Title).ToArray(), HorizontalAlignment=HorizontalAlignment.Stretch };
        var title=new TextBlock { FontSize=22, Classes={"title"}, TextWrapping=TextWrapping.Wrap };
        var description=new TextBlock { TextWrapping=TextWrapping.Wrap, Foreground=Ui.Muted };
        var progress=new TextBlock { Name="LabProgress", Foreground=Ui.Gold };
        var prompt=new TextBlock { Name="LabPrompt", FontSize=17, TextWrapping=TextWrapping.Wrap };
        var feedback=new TextBlock { Name="LabFeedback", TextWrapping=TextWrapping.Wrap, Foreground=Ui.Cream };
        var board=new UniformGrid { Columns=3, Rows=2, Height=148 };
        var answer=new Button { Name="LabCorrect", Classes={"gold"}, HorizontalAlignment=HorizontalAlignment.Stretch };
        var alternative=new Button { Name="LabAlternative", HorizontalAlignment=HorizontalAlignment.Stretch };
        var watch=new Button { Name="LabWatch", Content="Watch demonstration ▶" };
        var reset=new Button { Name="LabReset", Content="Restart exercise" };
        var real=new Button { Name="LabRealEditor", Content="Open full instructions" };
        var live=new Button { Name="LabLive", Content="Try this in the actual editor", Classes={"gold"} };
        var completion=new TextBlock { Foreground=Ui.Muted, TextWrapping=TextWrapping.Wrap };
        var next=new Button { Content="Next workflow →" };
        int step=0; bool showingResult=false;
        CancellationTokenSource watchLoop=null;
        LabLesson Current()=>Labs[Math.Max(0,choice.SelectedIndex)];
        void Display(string[] cells)
        {
            board.Children.Clear();
            foreach(var cell in cells)
                board.Children.Add(new Border { Margin=new Thickness(3),Background=cell=="·"?Ui.Island:Ui.Island2,
                    BorderBrush=cell=="·"?Ui.Muted:Ui.Gold,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),
                    Child=new TextBlock { Text=cell, FontSize=19, Foreground=cell=="·"?Ui.Muted:Ui.Cream,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center } });
        }
        void Refresh()
        {
            var lesson=Current();
            title.Text=lesson.Title;description.Text=lesson.Purpose;
            completion.Text=$"{_completedLabs.Count} of {Labs.Length} workflows practiced this session.";
            bool done=step>=lesson.Steps.Length;
            progress.Text=done?"✓ Exercise complete":$"STEP {step+1} / {lesson.Steps.Length}";
            prompt.Text=done?"You understand the sequence. Now try it with the real editor.":lesson.Steps[step].Prompt;
            answer.IsVisible=alternative.IsVisible=!done;
            if(done){StopWatch();watch.IsEnabled=false;watch.Content="Watch demonstration ▶";return;}
            watch.IsEnabled=true;
            var s=lesson.Steps[step];
            answer.Content=showingResult?"Continue →":s.Action;alternative.Content=s.Alternative;alternative.IsEnabled=!showingResult;
            if(!showingResult) Display(step==0?["·","·","·","·","·","·"]:lesson.Steps[step-1].Cells);
        }
        void Advance()
        {
            var lesson=Current();if(step>=lesson.Steps.Length)return;
            if(!showingResult){showingResult=true;Display(lesson.Steps[step].Cells);feedback.Text=lesson.Steps[step].Result;}
            else {showingResult=false;step++;if(step==lesson.Steps.Length){_completedLabs.Add(lesson.Section);feedback.Text="Completed! No project data was changed.";}else feedback.Text="";}
            Refresh();
        }
        void StopWatch(){watchLoop?.Cancel();watchLoop?.Dispose();watchLoop=null;watch.Content="Watch demonstration ▶";}
        void Restart(){StopWatch();step=0;showingResult=false;feedback.Text="";Refresh();}
        answer.Click+=(_,_)=>{StopWatch();Advance();};
        alternative.Click+=(_,_)=>feedback.Text="Not quite. "+Current().Steps[step].Prompt+" Try the other action.";
        async Task Play(CancellationToken token)
        {
            try
            {
                while(!token.IsCancellationRequested)
                {
                    await Task.Delay(2500,token).ConfigureAwait(false);
                    await Dispatcher.UIThread.InvokeAsync(()=>{if(!token.IsCancellationRequested)Advance();});
                }
            }
            catch(OperationCanceledException){}
        }
        watch.Click+=(_,_)=>{
            if(watchLoop!=null){StopWatch();return;}
            Restart();watch.Content="Pause demonstration";watchLoop=new CancellationTokenSource();
            var token=watchLoop.Token;Advance();_=Play(token);
        };
        reset.Click+=(_,_)=>Restart();
        choice.SelectionChanged+=(_,_)=>Restart();
        next.Click+=(_,_)=>choice.SelectedIndex=(choice.SelectedIndex+1)%Labs.Length;
        real.Click+=(_,_)=>{var topic=Current().Section;_labWindow.Close();OpenGuide(topic);};
        live.Click+=(_,_)=>{
            var section=Current().Section;
            _labWindow.Close();
            GuideWindow?.Close();
            if(section=="World"){ShowOverview();return;}
            if(section=="Maps"){DungeonOverviewAction=EnterDungeonOverview();return;}
            if(section=="Campaign"){ShowCampaign();return;}
            if(section is "Enemies" or "Attacks" or "Art" or "Database"){_=EditDatabase();return;}
            if(section=="Testing"){OpenGuide("Testing");return;}
            ShowEditor();
            StartPractice(section switch{"Start"=>"Stamp","Events"=>"Placement",_=>section});
        };
        var content=new StackPanel { Spacing=10, Margin=new Thickness(20),Children={
            new TextBlock { Text="LEARNING LAB  •  SAFE PRACTICE",Foreground=Ui.Gold,FontWeight=FontWeight.Bold },
            new TextBlock {Text="Watch each demonstration or choose the correct editor actions yourself. This is a schematic practice board, not your project.",TextWrapping=TextWrapping.Wrap},
            choice,title,description,progress,prompt,board,answer,alternative,feedback,
            new WrapPanel{ItemSpacing=8,LineSpacing=6,Children={watch,reset,next}},completion, new WrapPanel{ItemSpacing=8,LineSpacing=6,Children={live,real}} }};
        _labWindow=new Window {Title="GD Editor • Learning lab",Width=680,Height=760,MinWidth=420,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
            Content=new ScrollViewer{Content=content,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled}};
        _labWindow.Closed+=(_,_)=>{StopWatch();_labWindow=null;};
        TitleChrome.Dialog(_labWindow);FitGenerator(_labWindow);
        choice.SelectedIndex=Math.Max(0,Array.FindIndex(Labs,l=>l.Section==section));
        _labWindow.Show(GuideWindow ?? this);
    }

    internal Window LearningLabWindow=>_labWindow;
}
