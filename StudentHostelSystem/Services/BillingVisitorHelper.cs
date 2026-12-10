using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using QRCoder;

namespace StudentHostelSystem.Services;

public class BillingVisitorHelper(IConfiguration cfg)
{
    public static int GetUserId(ClaimsPrincipal user)
    {
        return int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out int id) ? id : 0;
    }

    public static byte[] GenerateQrCodePng(string payload)
    {
        using var qrGen = new QRCodeGenerator();
        using var qrData = qrGen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        var qrCode = new PngByteQRCode(qrData);
        return qrCode.GetGraphic(8);
    }

    public bool TrySendEmail(MailMessage mail, out string error)
    {
        error = "";
        string host = cfg["Email:SmtpHost"] ?? "";
        int port = int.TryParse(cfg["Email:SmtpPort"], out int p) ? p : 587;
        bool enableSsl = !bool.TryParse(cfg["Email:EnableSsl"], out bool ssl) || ssl;
        string user = cfg["Email:Username"] ?? "";
        string pass = cfg["Email:Password"] ?? "";
        string fromEmail = string.IsNullOrWhiteSpace(cfg["Email:FromEmail"]) ? user : cfg["Email:FromEmail"]!;
        string fromName = string.IsNullOrWhiteSpace(cfg["Email:FromName"]) ? "SHMS Hostel Office" : cfg["Email:FromName"]!;

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pass))
        {
            error = "Email SMTP not configured.";
            return false;
        }

        try
        {
            mail.From ??= new MailAddress(fromEmail, fromName);
            using var smtp = new SmtpClient(host, port)
            {
                EnableSsl = enableSsl,
                UseDefaultCredentials = false,
                Credentials = new NetworkCredential(user, pass),
                Timeout = 15000
            };
            smtp.Send(mail);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
