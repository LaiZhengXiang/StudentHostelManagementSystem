using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using System.Text;

namespace StudentHostelSystem.Controllers;

// Batch Room Creation by CSV upload (PIC: Lai Zheng Xiang)
// Step 1: admin uploads a CSV  ->  Step 2: preview with errors  ->  Step 3: import the valid rows.
// CSV columns: BlockId,Floor,UnitNo,RoomNo,Size,Rent,Status   (Status is optional, default Available)
[Authorize(Roles = "Admin")]
public class RoomBatchController(DB db) : Controller
{
    private const int MaxRows = 500;

    // GET: RoomBatch
    public IActionResult Index()
    {
        return View(new RoomBatchVM());
    }

    // GET: RoomBatch/Sample   -> downloads an example CSV
    public IActionResult Sample()
    {
        var csv = """
            BlockId,Floor,UnitNo,RoomNo,Size,Rent,Status
            A,1,1,A,Single,450,Available
            A,1,1,B,Double,300,Available
            A,1,2,A,Double,300,
            A,1,2,B,Double,300,Maintenance
            """;
        return File(Encoding.UTF8.GetBytes(csv), "text/csv", "rooms-sample.csv");
    }

    // POST: RoomBatch/Preview   (step 2: read the file and show what would be imported)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Preview(RoomBatchVM vm)
    {
        if (vm.File != null)
        {
            if (!Path.GetExtension(vm.File.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(nameof(RoomBatchVM.File), "Only .csv files are allowed.");
            }
            else if (vm.File.Length > 1024 * 1024)
            {
                ModelState.AddModelError(nameof(RoomBatchVM.File), "CSV file can't be bigger than 1MB.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(nameof(Index), vm);
        }

        string csv;
        using (var reader = new StreamReader(vm.File!.OpenReadStream()))
        {
            csv = reader.ReadToEnd();
        }

        var rows = Check(csv);
        if (rows.Count == 0)
        {
            ModelState.AddModelError(nameof(RoomBatchVM.File), "The file has no rooms in it.");
            return View(nameof(Index), vm);
        }
        if (rows.Count > MaxRows)
        {
            ModelState.AddModelError(nameof(RoomBatchVM.File), $"Too many rows ({rows.Count}). Upload at most {MaxRows} rooms at a time.");
            return View(nameof(Index), vm);
        }

        // The CSV text goes back to the page in a hidden box, so Import can check it again
        ViewBag.Csv = csv;
        ViewBag.FileName = vm.File.FileName;
        return View(rows);
    }

    // POST: RoomBatch/Import   (step 3: save the valid rows)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Import(string csv)
    {
        // Check again: the data may have changed since the preview
        var rows = Check(csv ?? "");
        if (rows.Count > MaxRows)
        {
            TempData["Info"] = $"Too many rows. Upload at most {MaxRows} rooms at a time.";
            return RedirectToAction(nameof(Index));
        }

        var valid = rows.Where(r => r.IsValid).ToList();
        if (valid.Count == 0)
        {
            TempData["Info"] = "Nothing imported: every row has an error.";
            return RedirectToAction(nameof(Index));
        }

        foreach (var r in valid.Where(r => r.NewUnit))
        {
            db.Units.Add(new Unit
            {
                Id = r.UnitId,
                BlockId = r.BlockId,
                Floor = r.FloorValue,
                UnitNo = r.UnitNoValue.ToString("00"),
            });
        }

        foreach (var r in valid)
        {
            db.Rooms.Add(new Room
            {
                Id = r.RoomId,
                UnitId = r.UnitId,
                RoomNo = r.RoomNo,
                Size = r.Size,
                Rent = r.RentValue,
                Status = r.Status,
                PhotoURL = "",
            });
        }

        // One SaveChanges = one transaction: either everything is saved or nothing is
        db.SaveChanges();

        var newUnits = valid.Count(r => r.NewUnit);
        var skipped = rows.Count - valid.Count;
        TempData["Info"] = $"Imported {valid.Count} room(s)"
            + (newUnits > 0 ? $" and created {newUnits} new unit(s)" : "")
            + (skipped > 0 ? $". Skipped {skipped} row(s) with errors." : ".");

        return RedirectToAction("Index", "Room");
    }

    // Reads every CSV line and checks it. Each row gets a list of errors (empty = OK).
    private List<RoomCsvRow> Check(string csv)
    {
        // Load what already exists once, instead of asking the database for every row
        var blocks = db.Blocks.Select(b => b.Id).ToHashSet();
        var units = db.Units.Select(u => u.Id).ToHashSet();
        var rooms = db.Rooms.Select(r => r.Id).ToHashSet();

        var roomsInFile = new HashSet<string>();   // to catch the same room twice in one file
        var newUnits = new HashSet<string>();      // units this file will create
        var rows = new List<RoomCsvRow>();

        var lines = csv.Replace("\r", "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim().TrimStart('﻿');   // ﻿ = invisible mark Excel adds at the start
            if (line == "") continue;
            if (rows.Count == 0 && line.StartsWith("BlockId", StringComparison.OrdinalIgnoreCase)) continue;   // header row

            var row = new RoomCsvRow { Line = i + 1 };
            rows.Add(row);

            var c = line.Split(',').Select(x => x.Trim()).ToArray();
            if (c.Length < 6 || c.Length > 7)
            {
                row.BlockId = line;
                row.Errors.Add("Needs 6 or 7 values: BlockId, Floor, UnitNo, RoomNo, Size, Rent, Status.");
                continue;
            }

            row.BlockId = c[0].ToUpper();
            row.Floor = c[1];
            row.UnitNo = c[2];
            row.RoomNo = c[3].ToUpper();
            row.Size = c[4];
            row.Rent = c[5];
            row.Status = c.Length == 7 && c[6] != "" ? c[6] : "Available";

            // Same rules as the Add Block / Add Unit / Add Room forms
            if (!blocks.Contains(row.BlockId))
                row.Errors.Add($"Block '{c[0]}' doesn't exist. Add it in Hostel Layout first.");

            if (!int.TryParse(row.Floor, out var floor) || floor < 1 || floor > 50)
                row.Errors.Add("Floor must be a number from 1 to 50.");

            if (!int.TryParse(row.UnitNo, out var unitNo) || unitNo < 1 || unitNo > 99)
                row.Errors.Add("Unit No must be a number from 1 to 99.");

            if (row.RoomNo.Length != 1 || !char.IsAsciiLetter(row.RoomNo[0]))
                row.Errors.Add("Room No must be one letter, e.g. A.");

            if (row.Size.Equals("Single", StringComparison.OrdinalIgnoreCase)) row.Size = "Single";
            else if (row.Size.Equals("Double", StringComparison.OrdinalIgnoreCase)) row.Size = "Double";
            else row.Errors.Add("Size must be Single or Double.");

            if (!decimal.TryParse(row.Rent, NumberStyles.Number, CultureInfo.InvariantCulture, out var rent) || rent < 50 || rent > 5000)
                row.Errors.Add("Rent must be a number from 50 to 5000.");

            if (row.Status.Equals("Available", StringComparison.OrdinalIgnoreCase)) row.Status = "Available";
            else if (row.Status.Equals("Maintenance", StringComparison.OrdinalIgnoreCase)) row.Status = "Maintenance";
            else row.Errors.Add("Status must be Available or Maintenance (or left empty).");

            if (!row.IsValid) continue;

            // All values are fine: build the IDs and check for duplicates
            row.FloorValue = floor;
            row.UnitNoValue = unitNo;
            row.RentValue = rent;
            row.UnitId = $"{row.BlockId}-{floor:00}-{unitNo:00}";
            row.RoomId = $"{row.UnitId}-{row.RoomNo}";

            if (rooms.Contains(row.RoomId))
                row.Errors.Add($"Room {row.RoomId} already exists.");
            else if (!roomsInFile.Add(row.RoomId))
                row.Errors.Add($"Room {row.RoomId} appears more than once in this file.");

            // The first valid row of a unit that doesn't exist yet will create it
            if (row.IsValid && !units.Contains(row.UnitId) && newUnits.Add(row.UnitId))
                row.NewUnit = true;
        }

        return rows;
    }
}
