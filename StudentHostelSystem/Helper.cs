using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace StudentHostelSystem;

public record PhoneCountry(
    string Code,
    string Name,
    string DialCode,
    string Pattern,
    string Example,
    bool StripLeadingZero,
    string FlagSvg);

public class Helper(IWebHostEnvironment en, IHttpContextAccessor ct, IConfiguration cfg)
{
    // ------------------------------------------------------------------------
    // Country Phone Codes & Formatting
    // ------------------------------------------------------------------------

    private static string Svg(string inner) =>
        $"<svg class=\"country-flag\" viewBox=\"0 0 24 16\" width=\"22\" height=\"15\" aria-hidden=\"true\">{inner}</svg>";

    public static readonly PhoneCountry[] PhoneCountries =
    [
        new("MY", "Malaysia", "+60", @"^0?(?:11\d{8}|15\d{8}|1[02-46-9]\d{7}|[3-9]\d{7,8})$", "e.g. 12-3456789 or 11-12345678", true, Svg("<rect width=\"24\" height=\"16\" fill=\"#fff\"/><path d=\"M0 0h24v1.14H0zm0 2.28h24v1.14H0zm0 2.28h24v1.14H0zm0 2.28h24v1.14H0zm0 2.28h24v1.14H0zm0 2.28h24v1.14H0zm0 2.28h24V16H0z\" fill=\"#c00\"/><rect width=\"12\" height=\"9.1\" fill=\"#010066\"/><circle cx=\"5.3\" cy=\"4.55\" r=\"2.6\" fill=\"#fc0\"/><circle cx=\"6.1\" cy=\"4.55\" r=\"2.1\" fill=\"#010066\"/><circle cx=\"8.2\" cy=\"4.55\" r=\"1.1\" fill=\"#fc0\"/>")),
        new("SG", "Singapore", "+65", @"^[3689]\d{7}$", "e.g. 9123 4567 (8 digits)", false, Svg("<rect width=\"24\" height=\"8\" fill=\"#ef3340\"/><rect y=\"8\" width=\"24\" height=\"8\" fill=\"#fff\"/><circle cx=\"5.5\" cy=\"4\" r=\"2.3\" fill=\"#fff\"/><circle cx=\"6.4\" cy=\"4\" r=\"2\" fill=\"#ef3340\"/><circle cx=\"8.5\" cy=\"3.2\" r=\".45\" fill=\"#fff\"/><circle cx=\"8.5\" cy=\"4.8\" r=\".45\" fill=\"#fff\"/><circle cx=\"7.4\" cy=\"4\" r=\".45\" fill=\"#fff\"/>")),
        new("ID", "Indonesia", "+62", @"^0?(?:8\d{8,11}|[2-7]\d{6,9})$", "e.g. 812-3456-7890", true, Svg("<rect width=\"24\" height=\"8\" fill=\"#ce1126\"/><rect y=\"8\" width=\"24\" height=\"8\" fill=\"#fff\"/>")),
        new("TH", "Thailand", "+66", @"^0?(?:[689]\d{8}|[2-7]\d{7})$", "e.g. 81-234-5678", true, Svg("<rect width=\"24\" height=\"16\" fill=\"#a51931\"/><rect y=\"2.7\" width=\"24\" height=\"10.6\" fill=\"#f4f5f8\"/><rect y=\"5.3\" width=\"24\" height=\"5.4\" fill=\"#2d2a4a\"/>")),
        new("BN", "Brunei", "+673", @"^[2-578]\d{6}$", "e.g. 712 3456 (7 digits)", false, Svg("<rect width=\"24\" height=\"16\" fill=\"#f7e017\"/><polygon points=\"0,2 24,11 24,14 0,5\" fill=\"#fff\"/><polygon points=\"0,5 24,14 24,16 19,16 0,8\" fill=\"#000\"/><circle cx=\"12\" cy=\"8\" r=\"2.2\" fill=\"#cf1126\"/>")),
        new("CN", "China", "+86", @"^(?:1[3-9]\d{9}|[2-9]\d{9,10})$", "e.g. 138 0013 8000 (11 digits)", false, Svg("<rect width=\"24\" height=\"16\" fill=\"#de2910\"/><polygon points=\"4.5,2.2 5.2,4.3 7.4,4.3 5.6,5.6 6.3,7.7 4.5,6.4 2.7,7.7 3.4,5.6 1.6,4.3 3.8,4.3\" fill=\"#ffde00\"/><circle cx=\"8.8\" cy=\"2.4\" r=\".55\" fill=\"#ffde00\"/><circle cx=\"10\" cy=\"3.8\" r=\".55\" fill=\"#ffde00\"/><circle cx=\"10\" cy=\"5.6\" r=\".55\" fill=\"#ffde00\"/><circle cx=\"8.8\" cy=\"7\" r=\".55\" fill=\"#ffde00\"/>")),
        new("IN", "India", "+91", @"^0?[6-9]\d{9}$", "e.g. 98765 43210 (10 digits)", true, Svg("<rect width=\"24\" height=\"5.33\" fill=\"#ff9933\"/><rect y=\"5.33\" width=\"24\" height=\"5.34\" fill=\"#fff\"/><rect y=\"10.67\" width=\"24\" height=\"5.33\" fill=\"#138808\"/><circle cx=\"12\" cy=\"8\" r=\"2\" fill=\"none\" stroke=\"#000080\" stroke-width=\".8\"/>")),
        new("JP", "Japan", "+81", @"^0?(?:[789]0\d{8}|[1-9]\d{8})$", "e.g. 90-1234-5678", true, Svg("<rect width=\"24\" height=\"16\" fill=\"#fff\"/><circle cx=\"12\" cy=\"8\" r=\"4.3\" fill=\"#bc002d\"/>")),
        new("KR", "South Korea", "+82", @"^0?(?:10\d{8}|1[16-9]\d{7,8}|[2-6]\d{7,8})$", "e.g. 10-1234-5678", true, Svg("<rect width=\"24\" height=\"16\" fill=\"#fff\"/><circle cx=\"12\" cy=\"8\" r=\"3.5\" fill=\"#cd2e3a\"/><path d=\"M8.5 8a3.5 3.5 0 0 0 7 0 1.75 1.75 0 0 1-3.5 0 1.75 1.75 0 0 0-3.5 0z\" fill=\"#0047a0\"/><path d=\"M4 3l2 2M18 5l2-2M4 13l2-2M18 11l2 2\" stroke=\"#111\" stroke-width=\"1.2\"/>")),
        new("TW", "Taiwan", "+886", @"^0?(?:9\d{8}|[2-8]\d{7,8})$", "e.g. 912-345-678", true, Svg("<rect width=\"24\" height=\"16\" fill=\"#fe0000\"/><rect width=\"12\" height=\"8\" fill=\"#000095\"/><circle cx=\"6\" cy=\"4\" r=\"2.2\" fill=\"#fff\"/>")),
        new("HK", "Hong Kong", "+852", @"^[2-9]\d{7}$", "e.g. 9123 4567 (8 digits)", false, Svg("<rect width=\"24\" height=\"16\" fill=\"#de2910\"/><circle cx=\"12\" cy=\"8\" r=\"2.8\" fill=\"#fff\"/><circle cx=\"12\" cy=\"8\" r=\"1\" fill=\"#de2910\"/>")),
        new("VN", "Vietnam", "+84", @"^0?(?:[35789]\d{8}|2\d{8,9})$", "e.g. 91 234 5678", true, Svg("<rect width=\"24\" height=\"16\" fill=\"#da251d\"/><polygon points=\"12,3.4 13.3,7.3 17.4,7.3 14.1,9.7 15.3,13.6 12,11.2 8.7,13.6 9.9,9.7 6.6,7.3 10.7,7.3\" fill=\"#ff0\"/>")),
        new("PH", "Philippines", "+63", @"^0?(?:9\d{9}|[2-8]\d{7,9})$", "e.g. 917 123 4567", true, Svg("<rect width=\"24\" height=\"8\" fill=\"#0038a8\"/><rect y=\"8\" width=\"24\" height=\"8\" fill=\"#ce1126\"/><polygon points=\"0,0 10.5,8 0,16\" fill=\"#fff\"/><circle cx=\"3.8\" cy=\"8\" r=\"1.7\" fill=\"#fcd116\"/>")),
        new("GB", "United Kingdom", "+44", @"^0?(?:7\d{9}|[12358]\d{8,9})$", "e.g. 7700 900123", true, Svg("<rect width=\"24\" height=\"16\" fill=\"#012169\"/><path d=\"M0 0l24 16M24 0L0 16\" stroke=\"#fff\" stroke-width=\"2.6\"/><path d=\"M0 0l24 16M24 0L0 16\" stroke=\"#c8102e\" stroke-width=\"1.3\"/><path d=\"M12 0v16M0 8h24\" stroke=\"#fff\" stroke-width=\"4\"/><path d=\"M12 0v16M0 8h24\" stroke=\"#c8102e\" stroke-width=\"2.4\"/>")),
        new("US", "United States", "+1", @"^[2-9]\d{2}[2-9]\d{6}$", "e.g. 202-555-0143 (10 digits)", false, Svg("<rect width=\"24\" height=\"16\" fill=\"#fff\"/><path d=\"M0 0h24v1.23H0zm0 2.46h24v1.23H0zm0 2.46h24v1.23H0zm0 2.46h24v1.23H0zm0 2.46h24v1.23H0zm0 2.46h24v1.23H0zm0 2.46h24V16H0z\" fill=\"#b22234\"/><rect width=\"10.5\" height=\"8.6\" fill=\"#3c3b6e\"/><circle cx=\"2.5\" cy=\"2.2\" r=\".55\" fill=\"#fff\"/><circle cx=\"5.2\" cy=\"2.2\" r=\".55\" fill=\"#fff\"/><circle cx=\"7.9\" cy=\"2.2\" r=\".55\" fill=\"#fff\"/><circle cx=\"3.8\" cy=\"4.3\" r=\".55\" fill=\"#fff\"/><circle cx=\"6.6\" cy=\"4.3\" r=\".55\" fill=\"#fff\"/><circle cx=\"2.5\" cy=\"6.4\" r=\".55\" fill=\"#fff\"/><circle cx=\"5.2\" cy=\"6.4\" r=\".55\" fill=\"#fff\"/><circle cx=\"7.9\" cy=\"6.4\" r=\".55\" fill=\"#fff\"/>")),
        new("AU", "Australia", "+61", @"^0?[23478]\d{8}$", "e.g. 412 345 678 (9 digits)", true, Svg("<rect width=\"24\" height=\"16\" fill=\"#00008b\"/><rect width=\"11\" height=\"8\" fill=\"#012169\"/><path d=\"M0 0l11 8M11 0L0 8\" stroke=\"#fff\" stroke-width=\"1.4\"/><path d=\"M5.5 0v8M0 4h11\" stroke=\"#fff\" stroke-width=\"2.2\"/><path d=\"M5.5 0v8M0 4h11\" stroke=\"#c8102e\" stroke-width=\"1.2\"/><circle cx=\"5.5\" cy=\"12\" r=\"1.3\" fill=\"#fff\"/><circle cx=\"17\" cy=\"4.5\" r=\".7\" fill=\"#fff\"/><circle cx=\"20\" cy=\"7\" r=\".7\" fill=\"#fff\"/><circle cx=\"18\" cy=\"11\" r=\".8\" fill=\"#fff\"/>")),
    ];

    public static string ValidatePhoneNumber(string? countryCode, string? localNumber)
    {
        var raw = (localNumber ?? "").Trim();
        if (raw == "") return "";

        var country = PhoneCountries.FirstOrDefault(c => c.Code == countryCode);
        if (country == null) return "Please select a valid country.";

        if (!Regex.IsMatch(raw, @"^[0-9\-\s]+$"))
        {
            return $"Phone number for {country.Name} ({country.DialCode}) can only contain digits, spaces, or dashes ({country.Example}).";
        }

        var digits = Regex.Replace(raw, @"[\s\-]", "");
        if (!Regex.IsMatch(digits, country.Pattern))
        {
            return $"Invalid {country.Name} ({country.DialCode}) phone format ({country.Example}).";
        }

        return "";
    }

    public string FormatPhone(string? countryCode, string? localNumber)
    {
        var country = PhoneCountries.FirstOrDefault(c => c.Code == countryCode) ?? PhoneCountries[0];
        var cleaned = (localNumber ?? "").Trim().TrimStart('+');

        var dialDigits = country.DialCode.TrimStart('+');
        if (cleaned.StartsWith(dialDigits + " ") || cleaned.StartsWith(dialDigits + "-"))
        {
            cleaned = cleaned[(dialDigits.Length + 1)..].Trim();
        }

        if (country.StripLeadingZero && cleaned.StartsWith('0'))
        {
            cleaned = cleaned[1..];
        }

        return $"{country.DialCode} {cleaned}";
    }

    public (string CountryCode, string LocalNumber) SplitPhone(string? fullPhone)
    {
        var value = (fullPhone ?? "").Trim();
        if (value == "") return ("MY", "");

        foreach (var c in PhoneCountries.OrderByDescending(x => x.DialCode.Length))
        {
            if (value.StartsWith(c.DialCode))
            {
                return (c.Code, value[c.DialCode.Length..].Trim());
            }
        }

        return ("MY", value);
    }

    // ------------------------------------------------------------------------
    // Auto-Generated IDs, in order of creation:
    // 26PMR10001, 26PMR10002, ... for Students and 26ADM10001, 26ADM10002, ... for Admins
    // (26 = year, then the next number after the highest one used this year)
    // ------------------------------------------------------------------------

    public string GenerateStudentNo(DB db)
    {
        var prefix = $"{DateTime.Now:yy}PMR";
        var used = db.Students.Where(s => s.StudentNo.StartsWith(prefix)).Select(s => s.StudentNo).ToList();
        return prefix + NextNumber(used, prefix);
    }

    public string GenerateAdminNo(DB db)
    {
        var prefix = $"{DateTime.Now:yy}ADM";
        var used = db.Admins.Where(a => a.StaffNo != null && a.StaffNo.StartsWith(prefix)).Select(a => a.StaffNo!).ToList();
        return prefix + NextNumber(used, prefix);
    }

    // Highest number after the prefix + 1 (starts at 10001)
    private static int NextNumber(List<string> used, string prefix)
    {
        var max = 10000;
        foreach (var no in used)
        {
            if (int.TryParse(no[prefix.Length..], out var n) && n > max) max = n;
        }
        return max + 1;
    }

    public string GenerateOtp()
    {
        return RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
    }

    // ------------------------------------------------------------------------
    // Photo Upload
    // ------------------------------------------------------------------------

    public string ValidatePhoto(IFormFile f)
    {
        var reType = new Regex(@"^image\/(jpeg|png)$", RegexOptions.IgnoreCase);
        var reName = new Regex(@"^.+\.(jpeg|jpg|png)$", RegexOptions.IgnoreCase);

        if (!reType.IsMatch(f.ContentType) || !reName.IsMatch(f.FileName))
        {
            return "Only JPG and PNG photo is allowed.";
        }
        if (f.Length > 1 * 1024 * 1024)
        {
            return "Photo size cannot exceed 1MB.";
        }

        // The name and type can be faked (e.g. a text file renamed to .png), so make sure it really is a picture.
        // Otherwise saving it later would crash the page.
        try
        {
            using var stream = f.OpenReadStream();
            Image.Identify(stream);
        }
        catch (Exception)
        {
            return "This file isn't a real JPG or PNG picture.";
        }

        return "";
    }

    // width/height: profile photos use the default 200x200; room photos pass 800x600
    public string SavePhoto(IFormFile f, string folder, int width = 200, int height = 200)
    {
        var dir = Path.Combine(en.WebRootPath, folder);
        Directory.CreateDirectory(dir);

        var file = Guid.NewGuid().ToString("n") + ".jpg";
        var path = Path.Combine(dir, file);

        var options = new ResizeOptions
        {
            Size = new(width, height),
            Mode = ResizeMode.Crop,
        };

        using var stream = f.OpenReadStream();
        using var img = Image.Load(stream);
        img.Mutate(x => x.Resize(options));
        img.SaveAsJpeg(path);

        return file;
    }

    public void DeletePhoto(string? file, string folder)
    {
        if (string.IsNullOrWhiteSpace(file)) return;
        file = Path.GetFileName(file);
        var path = Path.Combine(en.WebRootPath, folder, file);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    // ------------------------------------------------------------------------
    // Security Helper Functions
    // ------------------------------------------------------------------------

    private readonly PasswordHasher<object> ph = new();

    public string HashPassword(string password)
    {
        return ph.HashPassword(0, password);
    }

    public bool VerifyPassword(string? hash, string password)
    {
        if (string.IsNullOrWhiteSpace(hash)) return false;
        return ph.VerifyHashedPassword(0, hash, password) !=
               PasswordVerificationResult.Failed;
    }

    public async Task SignInAsync(User u, bool rememberMe)
    {
        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new(ClaimTypes.Name, u.Email),
            new(ClaimTypes.Role, u.Role),
            new(ClaimTypes.GivenName, u.Name),
        ];

        ClaimsIdentity identity = new(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        ClaimsPrincipal principal = new(identity);

        AuthenticationProperties properties = new()
        {
            IsPersistent = rememberMe,
        };

        await ct.HttpContext!.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            properties);
    }

    public async Task SignOutAsync()
    {
        await ct.HttpContext!.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        await ct.HttpContext!.SignOutAsync("External");
    }

    public string RandomPassword()
    {
        const string chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        return RandomNumberGenerator.GetString(chars, 10);
    }

    public string GenerateToken()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
    }

    // ------------------------------------------------------------------------
    // Email (SMTP)
    // ------------------------------------------------------------------------

    public bool IsEmailConfigured =>
        !string.IsNullOrWhiteSpace(cfg["Email:SmtpHost"]) &&
        !string.IsNullOrWhiteSpace(cfg["Email:Username"]) &&
        !string.IsNullOrWhiteSpace(cfg["Email:Password"]);

    public bool IsGoogleAuthConfigured =>
        !string.IsNullOrWhiteSpace(cfg["Authentication:Google:ClientId"]) &&
        !string.IsNullOrWhiteSpace(cfg["Authentication:Google:ClientSecret"]);

    // attachment (optional, added by Lai Zheng Xiang for the PDF offer letter):
    // a file name and its bytes, e.g. ("OfferLetter.pdf", pdfBytes)
    public async Task SendEmailAsync(string toEmail, string subject, string htmlBody, (string Name, byte[] Data)? attachment = null)
    {
        var host = cfg["Email:SmtpHost"] ?? throw new InvalidOperationException("Email:SmtpHost is missing.");
        var port = int.TryParse(cfg["Email:SmtpPort"], out var p) ? p : 587;
        var enableSsl = !bool.TryParse(cfg["Email:EnableSsl"], out var ssl) || ssl;
        var user = cfg["Email:Username"] ?? "";
        var pass = cfg["Email:Password"] ?? "";
        var fromEmail = string.IsNullOrWhiteSpace(cfg["Email:FromEmail"]) ? user : cfg["Email:FromEmail"]!;
        var fromName = string.IsNullOrWhiteSpace(cfg["Email:FromName"]) ? "SHMS Hostel Office" : cfg["Email:FromName"]!;

        using var msg = new MailMessage
        {
            From = new MailAddress(fromEmail, fromName),
            Subject = subject,
            Body = htmlBody,
            IsBodyHtml = true,
        };
        msg.To.Add(toEmail);

        if (attachment != null)
        {
            // The stream is closed when "msg" is disposed
            msg.Attachments.Add(new Attachment(new MemoryStream(attachment.Value.Data), attachment.Value.Name));
        }

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(user, pass),
            Timeout = 15000,
        };

        await client.SendMailAsync(msg);
    }
}
