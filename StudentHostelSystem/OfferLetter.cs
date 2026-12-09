using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace StudentHostelSystem;

// Builds the PDF offer letter + hostel agreement for an approved application (PIC: Lai Zheng Xiang)
// Uses QuestPDF: each "Item()" is one block on the page, stacked top to bottom.
public static class OfferLetter
{
    // Hostel agreement terms. Also shown on the e-signature page, so the student signs exactly this.
    public static readonly string[] Terms =
    [
        "Rent is billed every month and must be paid by the due date shown on each bill. Late payment may be fined.",
        "Collect your room key at the hostel office from the contract start date. Bring your student ID.",
        "Keep your room clean. Damage to the room or furniture will be charged to you.",
        "Visitors must be registered in SHMS before the visit and may only come during visiting hours.",
        "Smoking, cooking appliances and pets are not allowed in the room.",
        "Your contract cannot go past your graduation date. Request a renewal in SHMS before it ends.",
        "Request check-out in SHMS before you leave, and return the key after the room is inspected.",
    ];

    private const string Brand = "#0e9f8f";   // student teal

    // a must include Student and Room -> Unit -> Block
    public static byte[] Build(RoomApplication a, byte[]? signature)
    {
        // Contract length in months: 13 Dec 2026 to 12 Jun 2027 -> the day after the end is 13 Jun 2027 -> 6 months
        var dayAfterEnd = a.EndDate.AddDays(1);
        var months = (dayAfterEnd.Year - a.StartDate.Year) * 12 + dayAfterEnd.Month - a.StartDate.Month;
        var letterDate = (a.ApprovedAt ?? DateTime.Now).ToString("d MMMM yyyy");

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(45);
            page.DefaultTextStyle(t => t.FontSize(10.5f).LineHeight(1.35f));

            // ---------- Header ----------
            page.Header().PaddingBottom(15).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("SHMS").FontSize(22).Bold().FontColor(Brand);
                    c.Item().Text("Student Hostel Management System").FontColor(Colors.Grey.Darken1);
                });
                row.ConstantItem(170).AlignRight().Column(c =>
                {
                    c.Item().AlignRight().Text("Hostel Office").SemiBold();
                    c.Item().AlignRight().Text($"Ref: SHMS/APP/{a.Id:00000}").FontColor(Colors.Grey.Darken1);
                    c.Item().AlignRight().Text(letterDate).FontColor(Colors.Grey.Darken1);
                });
            });

            // ---------- Body ----------
            page.Content().Column(col =>
            {
                col.Spacing(10);

                col.Item().LineHorizontal(1).LineColor(Brand);
                col.Item().PaddingTop(5).Text("Hostel Offer Letter & Agreement").FontSize(16).Bold();

                col.Item().Text($"Dear {a.Student.Name} ({a.Student.StudentNo}),");
                col.Item().Text(t =>
                {
                    t.Span("We are pleased to offer you a place in our hostel. Your application for ");
                    t.Span($"Room {a.Room.Id}").SemiBold();
                    t.Span(" has been approved. The details of your tenancy are below.");
                });

                // Details table: label | value
                col.Item().Border(1).BorderColor(Colors.Grey.Lighten2).Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(150);
                        c.RelativeColumn();
                    });

                    void Row(string label, string value)
                    {
                        table.Cell().Background(Colors.Grey.Lighten4).Padding(6).Text(label).SemiBold();
                        table.Cell().Padding(6).Text(value);
                    }

                    Row("Block", a.Room.Unit.Block.Name);
                    Row("Floor / Unit", $"Floor {a.Room.Unit.Floor}, Unit {a.Room.UnitId}");
                    Row("Room", $"{a.Room.Id} ({a.Room.Size})");
                    Row("Monthly rent", $"RM {a.Room.Rent:N2}");
                    Row("Contract period", $"{a.StartDate:d MMMM yyyy} to {a.EndDate:d MMMM yyyy} ({months} months)");
                    Row("Total rent", $"RM {a.Room.Rent * months:N2}");
                });

                col.Item().PaddingTop(5).Text("Terms of the hostel agreement").FontSize(12).Bold();
                for (var i = 0; i < Terms.Length; i++)
                {
                    var n = i + 1;
                    col.Item().Row(r =>
                    {
                        r.ConstantItem(18).Text($"{n}.");
                        r.RelativeItem().Text(Terms[n - 1]);
                    });
                }

                // ---------- Signature ----------
                col.Item().PaddingTop(15).Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().Text("Student's signature").SemiBold();
                        if (signature != null)
                        {
                            c.Item().Height(60).Width(180).Image(signature).FitArea();
                            c.Item().Text($"Signed electronically on {a.SignedAt:d MMMM yyyy, h:mm tt}").FontSize(9).FontColor(Colors.Grey.Darken1);
                        }
                        else
                        {
                            c.Item().PaddingTop(10).Text("Please log in to SHMS and sign this agreement online (My Room > My Application).")
                                .FontSize(9.5f).Italic().FontColor(Colors.Red.Darken1);
                        }
                    });
                    row.ConstantItem(180).Column(c =>
                    {
                        c.Item().Text("Issued by").SemiBold();
                        c.Item().PaddingTop(25).Text("SHMS Hostel Office");
                        c.Item().Text("This letter is generated by the system.").FontSize(9).FontColor(Colors.Grey.Darken1);
                    });
                });
            });

            // ---------- Footer ----------
            page.Footer().AlignCenter().Text(t =>
            {
                t.Span("Student Hostel Management System  |  Page ").FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                t.CurrentPageNumber().FontSize(8.5f).FontColor(Colors.Grey.Darken1);
            });
        })).GeneratePdf();
    }
}
