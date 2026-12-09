using StudentHostelSystem.Models;

namespace StudentHostelSystem;

// What is inside a block or a unit: floors, units, rooms (single/double) and beds (PIC: Lai Zheng Xiang)
public class SpaceStats
{
    public List<int> Floors { get; set; } = [];
    public int Units { get; set; }
    public int Singles { get; set; }
    public int Doubles { get; set; }
    public int BedsTaken { get; set; }

    public int Rooms => Singles + Doubles;
    public int Beds => Singles + Doubles * 2;          // Single = 1 bed, Double = 2 beds
    public string FloorList => string.Join(", ", Floors);
}

// The block / unit the admin has clicked into, for the summary card at the top of Units and Rooms
public record ScopeVM(Block Block, Unit? Unit, int? Floor, SpaceStats Stats, string ClearUrl);

// Counts everything once, so every Room Management page can show the same summary.
public static class RoomStats
{
    // Returns two lookups: block ID -> its stats, unit ID -> its stats
    public static (Dictionary<string, SpaceStats> Blocks, Dictionary<string, SpaceStats> Units) Load(DB db)
    {
        var units = db.Units.Select(u => new { u.Id, u.BlockId, u.Floor }).ToList();
        var rooms = db.Rooms.Select(r => new { r.Id, r.UnitId, r.Size }).ToList();

        // Beds in use per room = applications that hold a bed (Approved ... Check-out requested)
        var taken = db.RoomApplications
            .Where(a => AppStatus.TakesBed.Contains(a.Status))
            .GroupBy(a => a.RoomId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionary(x => x.Key, x => x.Count);

        // 1. Each unit: count its rooms
        var unitStats = units.ToDictionary(u => u.Id, u =>
        {
            var mine = rooms.Where(r => r.UnitId == u.Id).ToList();
            return new SpaceStats
            {
                Floors = [u.Floor],
                Units = 1,
                Singles = mine.Count(r => r.Size == "Single"),
                Doubles = mine.Count(r => r.Size == "Double"),
                BedsTaken = mine.Sum(r => taken.GetValueOrDefault(r.Id)),
            };
        });

        // 2. Each block: add up its units
        var blockStats = units.GroupBy(u => u.BlockId)
            .ToDictionary(g => g.Key, g => Sum(g.Select(u => unitStats[u.Id])));

        return (blockStats, unitStats);
    }

    // Adds up several units (a floor, a block, or the whole hostel)
    public static SpaceStats Sum(IEnumerable<SpaceStats> parts)
    {
        var list = parts.ToList();
        return new SpaceStats
        {
            Floors = list.SelectMany(p => p.Floors).Distinct().Order().ToList(),
            Units = list.Sum(p => p.Units),
            Singles = list.Sum(p => p.Singles),
            Doubles = list.Sum(p => p.Doubles),
            BedsTaken = list.Sum(p => p.BedsTaken),
        };
    }
}
