using System.Globalization;
using System.Text;

namespace StudentHostelSystem.Services;

/// <summary>
/// Self-coded pure C# PDF 1.4 generator for official Hostel E-Receipts.
/// Produces a clean, valid PDF with accurate byte-offset xref table and zero external dependencies.
/// </summary>
public static class PdfReceiptGenerator
{
    public static byte[] GeneratePaymentReceipt(
        int receiptNo,
        string studentName,
        string studentNo,
        string studentEmail,
        string roomLabel,
        string billingMonth,
        DateOnly dueDate,
        decimal baseRent,
        decimal lateFine,
        decimal totalPaid,
        DateTime paidAt,
        string payPalTransactionId)
    {
        var content = new StringBuilder();
        double y = 760;

        void DrawText(double x, double posY, string text, string font = "F1", int size = 11, string color = "0.15 0.18 0.24")
        {
            content.AppendLine($"BT /{font} {size} Tf {color} rg {x.ToString(CultureInfo.InvariantCulture)} {posY.ToString(CultureInfo.InvariantCulture)} Td ({EscapePdf(text)}) Tj ET");
        }

        void DrawLine(double x1, double y1, double x2, double y2, double width = 0.8, string color = "0.82 0.85 0.90")
        {
            content.AppendLine($"{width.ToString(CultureInfo.InvariantCulture)} w {color} RG {x1.ToString(CultureInfo.InvariantCulture)} {y1.ToString(CultureInfo.InvariantCulture)} m {x2.ToString(CultureInfo.InvariantCulture)} {y2.ToString(CultureInfo.InvariantCulture)} l S");
        }

        void DrawRect(double x, double posY, double w, double h, string fillColor)
        {
            content.AppendLine($"{fillColor} rg {x.ToString(CultureInfo.InvariantCulture)} {posY.ToString(CultureInfo.InvariantCulture)} {w.ToString(CultureInfo.InvariantCulture)} {h.ToString(CultureInfo.InvariantCulture)} re f");
        }

        // Header banner
        DrawRect(40, 725, 515, 75, "0.10 0.24 0.44");
        DrawText(58, 768, "HOSTEL MANAGEMENT SYSTEM", "F2", 18, "1 1 1");
        DrawText(58, 745, "OFFICIAL PAYMENT E-RECEIPT", "F1", 11, "0.80 0.88 0.98");
        DrawText(425, 758, $"RECEIPT #{receiptNo:D6}", "F2", 12, "1 1 1");

        y = 695;
        DrawText(45, y, "PAID & VERIFIED", "F2", 12, "0.08 0.50 0.25");
        DrawText(360, y, $"Paid At: {paidAt:dd MMM yyyy, hh:mm tt}", "F1", 10, "0.35 0.40 0.48");
        y -= 14;
        DrawLine(40, y, 555, y, 1.0);

        // Student & Room Details
        y -= 24;
        DrawText(45, y, "BILLED TO", "F2", 10, "0.40 0.45 0.55");
        DrawText(320, y, "PAYMENT DETAILS", "F2", 10, "0.40 0.45 0.55");

        y -= 18;
        DrawText(45, y, $"Name: {studentName}", "F1", 11);
        DrawText(320, y, $"Billing Month: {billingMonth}", "F1", 11);

        y -= 16;
        DrawText(45, y, $"Student No: {studentNo}", "F1", 11);
        DrawText(320, y, $"Due Date: {dueDate:dd MMM yyyy}", "F1", 11);

        y -= 16;
        DrawText(45, y, $"Email: {studentEmail}", "F1", 11);
        DrawText(320, y, $"Transaction ID: {payPalTransactionId}", "F1", 10);

        y -= 16;
        DrawText(45, y, $"Hostel Room: {roomLabel}", "F1", 11);

        // Breakdown Table Header
        y -= 35;
        DrawRect(40, y - 6, 515, 24, "0.94 0.96 0.98");
        DrawText(52, y + 2, "DESCRIPTION", "F2", 10, "0.20 0.25 0.35");
        DrawText(455, y + 2, "AMOUNT (RM)", "F2", 10, "0.20 0.25 0.35");
        y -= 10;
        DrawLine(40, y, 555, y, 1.0);

        // Row 1: Monthly Hostel Rent
        y -= 22;
        DrawText(52, y, $"Monthly Hostel Room Rent ({billingMonth})", "F1", 11);
        DrawText(465, y, $"{baseRent:N2}", "F1", 11);
        y -= 10;
        DrawLine(40, y, 555, y, 0.5);

        // Row 2: Late Payment Fine
        y -= 22;
        DrawText(52, y, "Late Payment Fine", "F1", 11);
        DrawText(465, y, $"{lateFine:N2}", "F1", 11);
        y -= 10;
        DrawLine(40, y, 555, y, 1.0);

        // Total Row
        y -= 26;
        DrawRect(310, y - 8, 245, 28, "0.92 0.97 0.94");
        DrawText(322, y + 2, "TOTAL PAID:", "F2", 12, "0.08 0.45 0.22");
        DrawText(452, y + 2, $"RM {totalPaid:N2}", "F2", 12, "0.08 0.45 0.22");

        // Footer Note
        y -= 65;
        DrawLine(40, y, 555, y, 0.6);
        y -= 18;
        DrawText(45, y, "This is a computer-generated official e-receipt from the Hostel Management System.", "F1", 9, "0.45 0.50 0.58");
        y -= 14;
        DrawText(45, y, "No signature is required. Please retain this receipt for your personal records.", "F1", 9, "0.45 0.50 0.58");

        var streamBytes = Encoding.ASCII.GetBytes(content.ToString());

        using var ms = new MemoryStream();
        void WriteAscii(string s)
        {
            var b = Encoding.ASCII.GetBytes(s);
            ms.Write(b, 0, b.Length);
        }

        var offsets = new List<long>();
        WriteAscii("%PDF-1.4\n");

        // 1: Catalog
        offsets.Add(ms.Position);
        WriteAscii("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        // 2: Pages
        offsets.Add(ms.Position);
        WriteAscii("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");

        // 3: Page (A4: 595 x 842)
        offsets.Add(ms.Position);
        WriteAscii("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R /F2 5 0 R >> >> /Contents 6 0 R >>\nendobj\n");

        // 4: Helvetica
        offsets.Add(ms.Position);
        WriteAscii("4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n");

        // 5: Helvetica-Bold
        offsets.Add(ms.Position);
        WriteAscii("5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>\nendobj\n");

        // 6: Content stream
        offsets.Add(ms.Position);
        WriteAscii($"6 0 obj\n<< /Length {streamBytes.Length} >>\nstream\n");
        ms.Write(streamBytes, 0, streamBytes.Length);
        WriteAscii("\nendstream\nendobj\n");

        // Xref
        long xrefPos = ms.Position;
        WriteAscii($"xref\n0 {offsets.Count + 1}\n");
        WriteAscii("0000000000 65535 f \n");
        foreach (long offset in offsets)
        {
            WriteAscii($"{offset:D10} 00000 n \n");
        }

        WriteAscii($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF");
        return ms.ToArray();
    }

    private static string EscapePdf(string input)
    {
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            if (c == '\\' || c == '(' || c == ')')
                sb.Append('\\').Append(c);
            else if (c >= 32 && c <= 126)
                sb.Append(c);
            else
                sb.Append(' ');
        }
        return sb.ToString();
    }
}

