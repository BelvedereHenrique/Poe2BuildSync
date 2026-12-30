namespace Poe2BuildSync.Trials;

internal sealed record Room(int Id,int Column,int Y,string[] Tags,bool Entrance=false,bool Exit=false)
{
    internal string Code=>$"{(char)('A'+Column)}{(Y+30)/60}";
    // The eighth destination in the reference is a virtual end, not another column to detect.
    internal static readonly int[] Centers=[48,216,370,523,677,830,984];
    internal int X=>Centers[Column];
}

internal sealed record Passage(int From,int To,bool Provisional=false);
internal sealed record Floor(Room[] Rooms,Passage[] Links,int? Current=null,int? Target=null,
    int[]? Avoided=null,bool Locked=false,int Revision=0,string Viewport="",Passage[]? Rejected=null)
{
    internal static readonly Floor Empty=new([],[]);
    internal int[] Avoid=>Avoided??[];
    internal Room? Find(int? id)=>Rooms.FirstOrDefault(r=>r.Id==id);
    internal bool Valid()
    {
        if(Rooms.Length>64 || Links.Length>1024 || Rooms.Select(r=>r.Id).Distinct().Count()!=Rooms.Length ||
            Rooms.Any(r=>r.Column<0 || r.Column>=Room.Centers.Length || r.Y is <40 or >680 || r.Tags==null ||
                Rooms.Any(s=>r.Id!=s.Id && r.Column==s.Column && Math.Abs(r.Y-s.Y)<75))) return false;
        var known=Links.Concat(Rejected??[]).ToArray();
        return known.All(l=>Find(l.From)?.Column<Find(l.To)?.Column) &&
            known.DistinctBy(l=>(l.From,l.To)).Count()==known.Length &&
            (Current==null || Find(Current)!=null && !Avoid.Contains(Current.Value)) &&
            (Target==null || Find(Target)!=null && !Avoid.Contains(Target.Value)) &&
            Avoid.All(i=>Find(i)!=null);
    }
    internal Floor Set(Room room)
    {
        var next=this with {Rooms=[..Rooms.Where(r=>r.Id!=room.Id),room]};
        return next.Valid()?next:throw new InvalidOperationException("Keep rooms separate and all links pointing right.");
    }
    internal Floor Remove(int id)=>this with
    {
        Rooms=Rooms.Where(r=>r.Id!=id).ToArray(),
        Links=Links.Where(l=>l.From!=id && l.To!=id).ToArray(),
        Rejected=Rejected?.Where(l=>l.From!=id && l.To!=id).ToArray(),
        Current=Current==id?null:Current,Target=Target==id?null:Target,Avoided=Avoid.Where(i=>i!=id).ToArray()
    };
    internal Floor Reject(Passage link)=>this with
    {
        Links=Links.Where(l=>l!=link).ToArray(),
        Rejected=[..Rejected??[],link]
    };
    internal Floor Connect(int from,int to)
    {
        if(Find(from) is not {} a || Find(to) is not {} b || a.Column>=b.Column)
            throw new InvalidOperationException("Choose a room farther to the right.");
        var existing=Links.FirstOrDefault(l=>l.From==from && l.To==to);
        if(existing is {Provisional:false}) return Reject(existing);
        return this with {Links=[..Links.Where(l=>l!=existing),new(from,to)],
            Rejected=Rejected?.Where(l=>l.From!=from || l.To!=to).ToArray()};
    }
    // Preserve user choices only for identical, unambiguous node correspondence.
    internal Floor Reconcile(Floor old)
    {
        if(old.Viewport!=Viewport || old.Rooms.Length!=Rooms.Length || old.Rooms.Length==0) return this;
        var pairs=Rooms.Select(r=>(room:r,matches:old.Rooms.Where(o=>o.Column==r.Column && Math.Abs(o.Y-r.Y)<26).ToArray())).ToArray();
        if(pairs.Any(p=>p.matches.Length!=1)) return this;
        var ids=pairs.ToDictionary(p=>p.room.Id,p=>p.matches[0].Id);
        if(ids.Values.Distinct().Count()!=Rooms.Length) return this;
        var links=Links.Select(l=>new Passage(ids[l.From],ids[l.To],true)).ToArray();
        return old with {Links=[..old.Links.Where(l=>!l.Provisional),
            ..links.Where(l=>!old.Links.Any(o=>!o.Provisional && l.From==o.From && l.To==o.To)
                && old.Rejected?.Any(o=>l.From==o.From && l.To==o.To)!=true)],Locked=false};
    }
    internal static Floor Example()=>new([
        new(1,0,360,[],true),new(2,1,240,["Escape","Sacred Water"]),new(3,1,480,["Gauntlet"]),
        new(4,2,240,["Merchant"]),new(5,2,480,["Ritual"]),new(6,3,360,["Boss"],false,true)
    ],[new(1,2),new(1,3),new(2,4),new(3,4),new(3,5),new(4,6),new(5,6)],Viewport:"example");
}

internal sealed record Route(HashSet<int> Viable,HashSet<Passage> Paths,HashSet<int> Required,
    Dictionary<int,HashSet<int>> Downstream,bool ExitKnown,bool HasStart,bool Uncertain)
{
    internal static Route Calculate(Floor floor,bool preview=false)
    {
        var nodes=floor.Rooms.OrderBy(r=>r.Column).ToArray();
        var blocked=floor.Avoid.ToHashSet();
        var starts=floor.Current is {} current ? [current] : nodes.Where(r=>r.Entrance).Select(r=>r.Id).ToArray();
        var exits=nodes.Where(r=>r.Exit).Select(r=>r.Id).ToArray();
        var links=floor.Links.Where(l=>(preview || !l.Provisional) && !blocked.Contains(l.From) && !blocked.Contains(l.To)).ToArray();
        var downstream=nodes.ToDictionary(r=>r.Id,_=>new HashSet<int>());
        foreach(var room in nodes.Reverse())
            foreach(var l in links.Where(l=>l.From==room.Id))
            {
                downstream[room.Id].Add(l.To);
                downstream[room.Id].UnionWith(downstream[l.To]);
            }

        HashSet<int> Reach(IEnumerable<int> seeds,bool reverse=false,int? remove=null)
        {
            var result=seeds.Where(n=>n!=remove && !blocked.Contains(n)).ToHashSet();
            foreach(var node in reverse?nodes.Reverse():nodes)
            {
                if(!result.Contains(node.Id)) continue;
                foreach(var e in links.Where(l=>(reverse?l.To:l.From)==node.Id))
                {
                    int next=reverse?e.From:e.To;
                    if(next!=remove) result.Add(next);
                }
            }
            return result;
        }

        bool CanFinish(int remove)
        {
            var seen=Reach(starts,remove:remove);
            if(floor.Target is {} t)
            {
                if(!seen.Contains(t)) return false;
                seen=Reach([t],remove:remove);
            }
            return exits.Any(seen.Contains);
        }
        var front=Reach(starts);
        var tail=Reach(exits,true);
        HashSet<int> viable=[];
        HashSet<Passage> paths=[];
        void Segment(HashSet<int> part)
        {
            viable.UnionWith(part);
            paths.UnionWith(links.Where(l=>part.Contains(l.From) && part.Contains(l.To)));
        }
        if(floor.Target is {} target)
        {
            if(front.Contains(target) && (exits.Length==0 || tail.Contains(target)))
            {
                Segment([..front.Intersect(Reach([target],true))]);
                var after=Reach([target]);
                if(exits.Length>0) after.IntersectWith(tail);
                Segment(after);
            }
        }
        else
        {
            if(exits.Length>0) front.IntersectWith(tail);
            Segment(front);
        }
        bool uncertain=floor.Links.Any(l=>l.Provisional) || !floor.Locked;
        HashSet<int> required=uncertain || exits.Length==0 ? [] :
            [..viable.Where(i=>!CanFinish(i))];
        return new(viable,paths,required,downstream,exits.Length>0,starts.Length!=0,uncertain);
    }
}
