using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace StudentHostelSystem.Models;

// The database context: EF Core's "door" to the database.
// Each DbSet<T> below becomes one table in DB.mdf.
public class DB(DbContextOptions options) : DbContext(options)
{
    // DbSets (tables) will be added here by each module owner, e.g.
    // public DbSet<User> Users { get; set; }
    // public DbSet<Room> Rooms { get; set; }
}

// Entity classes will be added below this line (code-first + data annotations).
