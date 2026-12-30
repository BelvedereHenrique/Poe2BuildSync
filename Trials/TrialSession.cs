using System.Text.Json;

namespace Poe2BuildSync.Trials;

internal sealed record Colors(int? Room=null,int? Path=null);
internal sealed record TrialData(Guid Profile,string League,Guid Run,Altar Board,Floor[] Floors,
    int Number=1,int BoardRevision=0,bool Inventory=false,Dictionary<string,Colors>? Samples=null,int Version=1)
{
    internal static TrialData New(Guid profile,string league)=>new(profile,league,Guid.NewGuid(),Altar.Empty,
        Enumerable.Repeat(Floor.Empty,4).ToArray());
    internal Floor Map=>Floors[Number-1];

    internal void Validate()
    {
        if(Version!=1 || Number is <1 or >4 || Floors.Length!=4 || Floors.Any(f=>!f.Valid()) ||
           Board.Locked.Any(c=>c is <0 or >=20) || Board.Items.Any(i=>!Board.Fits(i) ||
           Board.Conflicts(i).Length!=0 || i.Item.Lines==null || i.Item.Unknown==null || i.Item.Rolls==null) ||
           Board.Items.DistinctBy(i=>i.Item.Id).Count()!=Board.Items.Length)
            throw new InvalidDataException("This trial cannot be opened safely.");
    }
}

internal sealed class TrialSession
{
    internal TrialData Data {get;private set;}
    internal string? Error {get;private set;}
    private readonly string? _file;
    private readonly List<Altar> _boards=[];
    private readonly List<Floor>[] _floors=[[],[],[],[]];
    internal bool CanUndoBoard=>_boards.Count!=0;
    internal bool CanUndoFloor=>_floors[Data.Number-1].Count!=0;

    internal TrialSession(Guid profile,string league,string? folder=null)
    {
        Data=TrialData.New(profile,league);
        if(folder==null) return;
        var scope=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(league)));
        _file=Path.Combine(folder,$"{profile:N}-{scope}.json");
        if(!File.Exists(_file)) return;
        try
        {
            var record=JsonSerializer.Deserialize<TrialData>(File.ReadAllText(_file))!;
            record.Validate();
            if(record.Profile!=profile || record.League!=league) throw new InvalidDataException();
            Data=record;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or
            JsonException or KeyNotFoundException or NullReferenceException or ArgumentException)
        {
            Error="Couldn’t load the saved trial. This temporary plan will leave that file untouched.";
            _file=null;
        }
    }

    private void Save(TrialData next)
    {
        next.Validate();
        if(_file!=null)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                File.WriteAllText(_file+".tmp",JsonSerializer.Serialize(next));
                File.Move(_file+".tmp",_file,true);
                Error=null;
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            { Error="Couldn’t save. Keep Waymark open and check the local storage folder."; }
        }
        Data=next;
    }
    private static void Remember<T>(List<T> history,T value)
    {
        if(history.Count>=50) history.RemoveAt(0);
        history.Add(value);
    }
    internal void SetBoard(Altar board)
    {
        var old=Data.Board;
        Save(Data with {Board=board,BoardRevision=Data.BoardRevision+1});
        Remember(_boards,old);
    }
    internal void SetMap(Floor floor,bool structure=true)
    {
        var old=Data.Map;
        if(structure && old.Locked) throw new InvalidOperationException("Unlock the floor before editing rooms or links.");
        WriteFloor(floor);
        Remember(_floors[Data.Number-1],old);
    }
    private void WriteFloor(Floor floor)
    {
        var floors=Data.Floors.ToArray();
        floors[Data.Number-1]=floor with {Revision=Data.Map.Revision+1};
        Save(Data with {Floors=floors});
    }
    internal void Undo(bool relics)
    {
        if(relics && CanUndoBoard)
        {
            Save(Data with {Board=_boards[^1],BoardRevision=Data.BoardRevision+1});
            _boards.RemoveAt(_boards.Count-1);
        }
        if(!relics && CanUndoFloor)
        {
            var list=_floors[Data.Number-1];
            WriteFloor(list[^1]);
            list.RemoveAt(list.Count-1);
        }
    }
    internal void ChooseFloor(int number)=>Save(Data with {Number=number});
    internal void SetInventory(bool inventory)=>Save(Data with {Inventory=inventory});
    internal void SetSamples(string key,Colors colors)
    {
        var samples=new Dictionary<string,Colors>(Data.Samples??[]){[key]=colors};
        Save(Data with {Samples=samples});
    }
    internal void NewRun()
    {
        Save(Data with {Run=Guid.NewGuid(),Number=1,Floors=Enumerable.Repeat(Floor.Empty,4).ToArray()});
        foreach(var list in _floors) list.Clear();
        _boards.Clear();
    }
}
