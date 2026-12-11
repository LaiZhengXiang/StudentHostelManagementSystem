using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace StudentHostelSystem.Controllers;

public class AccountController(DB db, Helper hp, IWebHostEnvironment env, IConfiguration cfg) : Controller
{
    // Login lockout rules, read from appsettings.json ("Login" section)
    private int MaxAttempts => cfg.GetValue("Login:MaxAttempts", 3);
    private TimeSpan LockoutTime => TimeSpan.FromSeconds(cfg.GetValue("Login:LockoutSeconds", 900));

    // Minimum wait between two OTP / reset emails, so nobody can flood an inbox
    // (appsettings.json "Email:CooldownSeconds")
    private TimeSpan EmailCooldown => TimeSpan.FromSeconds(cfg.GetValue("Email:CooldownSeconds", 60));

    // How long this user must still wait before we send another email of this kind.
    // Each email creates a UserToken, and the time it was sent = ExpiresAt - how long it is valid for.
    private TimeSpan WaitBeforeNextEmail(int userId, string purpose, TimeSpan validFor)
    {
        var lastExpiry = db.UserTokens
            .Where(t => t.UserId == userId && t.Purpose == purpose)
            .Max(t => (DateTime?)t.ExpiresAt);
        if (lastExpiry == null) return TimeSpan.Zero;   // never sent one

        var wait = lastExpiry.Value - validFor + EmailCooldown - DateTime.Now;
        return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
    }

    // 10 seconds -> "10 seconds", 900 seconds -> "15 minutes"
    private static string Describe(TimeSpan t)
    {
        if (t.TotalSeconds < 60)
        {
            var s = (int)Math.Ceiling(t.TotalSeconds);
            return s == 1 ? "1 second" : $"{s} seconds";
        }
        var m = (int)Math.Ceiling(t.TotalMinutes);
        return m == 1 ? "1 minute" : $"{m} minutes";
    }

    // GET: Account/Login
    public IActionResult Login(string? returnURL)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }
        ViewBag.ReturnURL = returnURL;
        return View();
    }

    // POST: Account/Login
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginVM vm, string? returnURL)
    {
        var input = (vm.EmailOrStudentId ?? "").Trim();
        User? u = null;
        if (input.Contains('@'))
        {
            var normEmail = input.ToLowerInvariant();
            u = db.Users.FirstOrDefault(x => x.Email == normEmail);
        }
        else if (Regex.IsMatch(input, @"^\d{2}PMR\d{5}$", RegexOptions.IgnoreCase))
        {
            // Full student ID, e.g. 26PMR10001
            var fullNo = input.ToUpperInvariant();
            u = db.Students.FirstOrDefault(s => s.StudentNo == fullNo);
        }
        else if (Regex.IsMatch(input, @"^\d{7}$"))
        {
            // Short student ID without "PMR", e.g. 2610001 = 26PMR10001
            var fullNo = $"{input[..2]}PMR{input[2..]}";
            u = db.Students.FirstOrDefault(s => s.StudentNo == fullNo);
        }

        if (u == null)
        {
            ModelState.AddModelError("", "Incorrect email/student ID or password.");
        }
        else if (!u.IsActive)
        {
            ModelState.AddModelError("", "This account has been deactivated. Please contact the hostel office.");
        }
        else if (u.LockoutEnd.HasValue && u.LockoutEnd.Value > DateTime.Now)
        {
            ModelState.AddModelError("", $"Too many failed attempts. Please try again in {Describe(u.LockoutEnd.Value - DateTime.Now)}.");
        }
        else if (string.IsNullOrWhiteSpace(u.PasswordHash))
        {
            ModelState.AddModelError("", "This account signs in with Google. Use \"Continue with Google\", or reset your password to create one.");
        }
        else if (!hp.VerifyPassword(u.PasswordHash, vm.Password ?? ""))
        {
            if (u.LockoutEnd.HasValue && u.LockoutEnd.Value <= DateTime.Now)
            {
                u.FailedLoginCount = 0;
                u.LockoutEnd = null;
            }

            u.FailedLoginCount++;
            if (u.FailedLoginCount >= MaxAttempts)
            {
                u.LockoutEnd = DateTime.Now.Add(LockoutTime);
                ModelState.AddModelError("", $"Too many failed attempts. Your account is locked for {Describe(LockoutTime)}.");
            }
            else
            {
                var remaining = MaxAttempts - u.FailedLoginCount;
                ModelState.AddModelError("", $"Incorrect email/student ID or password. {remaining} attempt(s) left.");
            }
            db.SaveChanges();
        }
        else if (!u.IsEmailVerified)
        {
            u.FailedLoginCount = 0;
            u.LockoutEnd = null;
            db.SaveChanges();

            var sent = await SendVerificationOtpAsync(u);
            TempData["Info"] = sent
                ? $"Your email is not verified yet. A new 6-digit OTP has been sent to {u.Email}."
                : "Your email is not verified yet. Please check your SMTP settings and click Resend OTP.";
            return RedirectToAction(nameof(VerifyEmail), new { email = u.Email });
        }

        if (ModelState.IsValid)
        {
            u!.FailedLoginCount = 0;
            u.LockoutEnd = null;
            db.SaveChanges();

            await hp.SignInAsync(u, vm.RememberMe);
            TempData["Info"] = $"Welcome back, {u.Name}!";

            if (!string.IsNullOrEmpty(returnURL) && Url.IsLocalUrl(returnURL))
            {
                return LocalRedirect(returnURL);
            }

            return RedirectToAction("Index", "Home");
        }

        ViewBag.ReturnURL = returnURL;
        return View(vm);
    }

    // GET: Account/ExternalLogin
    public IActionResult ExternalLogin(string? returnURL = null)
    {
        if (!hp.IsGoogleAuthConfigured)
        {
            TempData["Info"] = "Google Sign-In is not configured yet. Please add GOOGLE_CLIENT_ID and GOOGLE_CLIENT_SECRET in your .env file.";
            return RedirectToAction(nameof(Login));
        }

        var props = new AuthenticationProperties
        {
            RedirectUri = Url.Action(nameof(ExternalLoginCallback), new { returnURL }),
        };

        return Challenge(props, GoogleDefaults.AuthenticationScheme);
    }

    // GET: Account/ExternalLoginCallback
    public async Task<IActionResult> ExternalLoginCallback(string? returnURL = null, string? remoteError = null)
    {
        if (!string.IsNullOrEmpty(remoteError))
        {
            TempData["Info"] = $"Google sign-in failed: {remoteError}";
            return RedirectToAction(nameof(Login));
        }

        var ext = await HttpContext.AuthenticateAsync("External");
        if (!ext.Succeeded || ext.Principal == null)
        {
            TempData["Info"] = "Could not verify Google account. Please try again.";
            return RedirectToAction(nameof(Login));
        }

        var email = ext.Principal.FindFirstValue(ClaimTypes.Email)?.Trim().ToLowerInvariant();
        var googleId = ext.Principal.FindFirstValue(ClaimTypes.NameIdentifier)?.Trim();
        if (string.IsNullOrEmpty(email))
        {
            await HttpContext.SignOutAsync("External");
            TempData["Info"] = "Google account did not provide an email address.";
            return RedirectToAction(nameof(Login));
        }

        var existing = db.Users.FirstOrDefault(u => u.Email == email || (googleId != null && u.GoogleId == googleId));
        if (existing != null)
        {
            await HttpContext.SignOutAsync("External");

            if (!existing.IsActive)
            {
                TempData["Info"] = "Your account is inactive. Please contact the hostel office.";
                return RedirectToAction(nameof(Login));
            }

            if (existing.LockoutEnd.HasValue && existing.LockoutEnd.Value > DateTime.Now)
            {
                TempData["Info"] = $"Account locked until {existing.LockoutEnd.Value:h:mm tt}.";
                return RedirectToAction(nameof(Login));
            }

            if (string.IsNullOrEmpty(existing.GoogleId) && !string.IsNullOrEmpty(googleId))
            {
                existing.GoogleId = googleId;
            }
            existing.IsEmailVerified = true;
            existing.FailedLoginCount = 0;
            existing.LockoutEnd = null;
            db.SaveChanges();

            await hp.SignInAsync(existing, rememberMe: true);
            TempData["Info"] = $"Welcome back, {existing.Name}!";

            if (!string.IsNullOrEmpty(returnURL) && Url.IsLocalUrl(returnURL))
            {
                return LocalRedirect(returnURL);
            }

            return RedirectToAction("Index", "Home");
        }

        return RedirectToAction(nameof(GoogleRegister));
    }

    // GET: Account/GoogleRegister
    public async Task<IActionResult> GoogleRegister()
    {
        var ext = await HttpContext.AuthenticateAsync("External");
        var email = ext.Principal?.FindFirstValue(ClaimTypes.Email)?.Trim().ToLowerInvariant();
        if (!ext.Succeeded || string.IsNullOrEmpty(email))
        {
            TempData["Info"] = "Please sign in with Google first.";
            return RedirectToAction(nameof(Login));
        }

        if (db.Users.Any(u => u.Email == email))
        {
            await HttpContext.SignOutAsync("External");
            TempData["Info"] = "This email is already registered. Please sign in.";
            return RedirectToAction(nameof(Login));
        }

        return View(new GoogleRegisterVM
        {
            Email = email,
            Name = ext.Principal?.FindFirstValue(ClaimTypes.Name) ?? "",
        });
    }

    // POST: Account/GoogleRegister
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GoogleRegister(GoogleRegisterVM vm)
    {
        var ext = await HttpContext.AuthenticateAsync("External");
        var verifiedEmail = ext.Principal?.FindFirstValue(ClaimTypes.Email)?.Trim().ToLowerInvariant();
        var googleId = ext.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)?.Trim();
        if (!ext.Succeeded || string.IsNullOrEmpty(verifiedEmail))
        {
            TempData["Info"] = "Google session expired. Please try again.";
            return RedirectToAction(nameof(Login));
        }

        vm.Email = verifiedEmail;

        if (db.Users.Any(u => u.Email == verifiedEmail))
        {
            await HttpContext.SignOutAsync("External");
            TempData["Info"] = "This email is already registered. Please sign in.";
            return RedirectToAction(nameof(Login));
        }

        if (vm.GraduationDate < DateOnly.FromDateTime(DateTime.Today))
        {
            ModelState.AddModelError(nameof(GoogleRegisterVM.GraduationDate), "Graduation date cannot be in the past.");
        }

        if (ModelState.IsValid)
        {
            var studentNo = hp.GenerateStudentNo(db);
            var phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber);

            var student = new Student
            {
                Email = verifiedEmail,
                StudentNo = studentNo,
                Name = vm.Name.Trim(),
                Gender = vm.Gender,
                Phone = phone,
                GraduationDate = vm.GraduationDate,
                PasswordHash = "",
                PhotoURL = "",
                Role = "Student",
                IsEmailVerified = true,
                GoogleId = googleId,
                IsActive = true,
                CreatedAt = DateTime.Now,
            };

            db.Students.Add(student);
            db.SaveChanges();

            await HttpContext.SignOutAsync("External");
            await hp.SignInAsync(student, rememberMe: true);

            TempData["Info"] = $"Google registration complete! Your Student ID is {studentNo}.";
            return RedirectToAction("Index", "Home");
        }

        return View(vm);
    }

    // POST: Account/Logout
    // POST + anti-forgery token, so another website cannot log the user out with a hidden link.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await hp.SignOutAsync();
        TempData["Info"] = "You have been logged out.";
        return RedirectToAction("Index", "Home");
    }

    // The logged-in account no longer exists: clear the login cookie and go to the Login page.
    private SignOutResult SignOutToLogin() =>
        SignOut(new AuthenticationProperties { RedirectUri = Url.Action(nameof(Login)) },
                CookieAuthenticationDefaults.AuthenticationScheme);

    // GET: Account/AccessDenied
    public IActionResult AccessDenied()
    {
        return View();
    }

    // GET: Account/CheckEmail
    public bool CheckEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email)) return true;
        var normalized = email.Trim().ToLowerInvariant();
        return !db.Users.Any(u => u.Email == normalized);
    }

    // GET: Account/CheckStudentNo
    public bool CheckStudentNo(string studentNo, int id = 0)
    {
        if (string.IsNullOrWhiteSpace(studentNo)) return true;
        var sno = studentNo.Trim().ToUpperInvariant();
        return !db.Students.Any(s => s.StudentNo == sno && s.Id != id);
    }

    // GET: Account/CheckStaffNo
    public bool CheckStaffNo(string staffNo, int id = 0)
    {
        if (string.IsNullOrWhiteSpace(staffNo)) return true;
        var sno = staffNo.Trim().ToUpperInvariant();
        return !db.Admins.Any(a => a.StaffNo == sno && a.Id != id);
    }

    // GET: Account/Register
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }
        return View(new RegisterVM());
    }

    // POST: Account/Register
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterVM vm)
    {
        var email = vm.Email.Trim().ToLowerInvariant();

        if (ModelState.IsValid(nameof(RegisterVM.Email)) &&
            db.Users.Any(u => u.Email == email))
        {
            ModelState.AddModelError(nameof(RegisterVM.Email), "Email is already registered.");
        }

        if (vm.GraduationDate < DateOnly.FromDateTime(DateTime.Today))
        {
            ModelState.AddModelError(nameof(RegisterVM.GraduationDate), "Graduation date cannot be in the past.");
        }

        if (vm.Photo != null && ModelState.IsValid(nameof(RegisterVM.Photo)))
        {
            var err = hp.ValidatePhoto(vm.Photo);
            if (err != "") ModelState.AddModelError(nameof(RegisterVM.Photo), err);
        }

        if (ModelState.IsValid)
        {
            var sno = hp.GenerateStudentNo(db);
            var photoUrl = vm.Photo != null ? hp.SavePhoto(vm.Photo, "photos") : "";

            var student = new Student
            {
                Email = email,
                StudentNo = sno,
                Name = vm.Name.Trim(),
                Gender = vm.Gender,
                Phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber),
                GraduationDate = vm.GraduationDate,
                PasswordHash = hp.HashPassword(vm.Password),
                PhotoURL = photoUrl,
                Role = "Student",
                IsEmailVerified = false,
                IsActive = true,
                CreatedAt = DateTime.Now,
            };

            db.Students.Add(student);
            db.SaveChanges();

            var sent = await SendVerificationOtpAsync(student);
            TempData["Info"] = sent
                ? $"Account created! Your Student ID is {sno}. Please enter the 6-digit OTP sent to {student.Email}."
                : $"Account created (Student ID: {sno}), but email could not be sent right now. Check SMTP settings and click Resend OTP.";

            return RedirectToAction(nameof(VerifyEmail), new { email = student.Email });
        }

        return View(vm);
    }

    // GET: Account/VerifyEmail
    public IActionResult VerifyEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return RedirectToAction(nameof(Login));
        }

        return View(new VerifyEmailVM
        {
            Email = email.Trim().ToLowerInvariant(),
        });
    }

    // POST: Account/VerifyEmail
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult VerifyEmail(VerifyEmailVM vm)
    {
        var email = vm.Email.Trim().ToLowerInvariant();
        var u = db.Users.FirstOrDefault(x => x.Email == email);

        if (u == null)
        {
            ModelState.AddModelError("", "Account not found.");
            return View(vm);
        }

        if (u.IsEmailVerified)
        {
            TempData["Info"] = "Your email is already verified. Please log in.";
            return RedirectToAction(nameof(Login));
        }

        var code = vm.Code.Trim();
        var tokenRow = db.UserTokens.FirstOrDefault(t =>
            t.UserId == u.Id &&
            t.Code == code &&
            t.Purpose == "EmailVerification" &&
            !t.IsUsed &&
            t.ExpiresAt > DateTime.Now);

        if (tokenRow == null)
        {
            ModelState.AddModelError(nameof(VerifyEmailVM.Code), "Invalid or expired OTP code.");
        }

        if (ModelState.IsValid)
        {
            u.IsEmailVerified = true;
            tokenRow!.IsUsed = true;
            db.SaveChanges();

            TempData["Info"] = "Email verified successfully! You can now log in.";
            return RedirectToAction(nameof(Login));
        }

        return View(vm);
    }

    // POST: Account/ResendOtp
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendOtp(string email)
    {
        var normEmail = (email ?? "").Trim().ToLowerInvariant();
        var u = db.Users.FirstOrDefault(x => x.Email == normEmail);
        if (u == null)
        {
            TempData["Info"] = "Account not found.";
            return RedirectToAction(nameof(Login));
        }

        if (u.IsEmailVerified)
        {
            TempData["Info"] = "Email is already verified. Please log in.";
            return RedirectToAction(nameof(Login));
        }

        var wait = WaitBeforeNextEmail(u.Id, "EmailVerification", TimeSpan.FromMinutes(15));
        if (wait > TimeSpan.Zero)
        {
            TempData["Info"] = $"Please wait {Describe(wait)} before requesting a new code.";
            return RedirectToAction(nameof(VerifyEmail), new { email = u.Email });
        }

        var sent = await SendVerificationOtpAsync(u);
        TempData["Info"] = sent
            ? $"A new 6-digit OTP has been sent to {u.Email}."
            : "Could not send OTP email. Please check SMTP settings in .env.";

        return RedirectToAction(nameof(VerifyEmail), new { email = u.Email });
    }

    private async Task<bool> SendVerificationOtpAsync(User u)
    {
        var oldOtps = db.UserTokens
            .Where(t => t.UserId == u.Id && t.Purpose == "EmailVerification" && !t.IsUsed)
            .ToList();
        foreach (var old in oldOtps) old.IsUsed = true;

        var otp = hp.GenerateOtp();
        var row = new UserToken
        {
            UserId = u.Id,
            Code = otp,
            Purpose = "EmailVerification",
            ExpiresAt = DateTime.Now.AddMinutes(15),
            IsUsed = false,
        };
        db.UserTokens.Add(row);
        db.SaveChanges();

        if (!hp.IsEmailConfigured) return false;

        var encodedName = WebUtility.HtmlEncode(u.Name);
        var body = $"""
            <div style="font-family:Segoe UI,Arial,sans-serif;max-width:520px;margin:auto;padding:24px;border:1px solid #e4e9f2;border-radius:12px;">
                <h2 style="color:#16213e;margin-top:0;">Verify Your SHMS Email</h2>
                <p>Hi {encodedName},</p>
                <p>Use the 6-digit OTP code below to verify your Student Hostel Management System account (valid for 15 minutes):</p>
                <div style="font-size:28px;font-weight:700;letter-spacing:6px;background:#f4f7fc;padding:14px 20px;border-radius:10px;text-align:center;color:#2f6fed;margin:20px 0;">
                    {otp}
                </div>
                <p style="font-size:12px;color:#6b7489;margin-bottom:0;">If you did not register for SHMS, you can safely ignore this email.</p>
            </div>
            """;

        try
        {
            await hp.SendEmailAsync(u.Email, "SHMS - Email Verification OTP", body);
            return true;
        }
        catch
        {
            row.IsUsed = true;
            db.SaveChanges();
            return false;
        }
    }

    // GET: Account/UpdatePassword
    [Authorize]
    public IActionResult UpdatePassword()
    {
        var u = db.Users.Find(User.GetUserId());
        if (u == null) return SignOutToLogin();

        return View(new UpdatePasswordVM
        {
            HasPassword = !string.IsNullOrWhiteSpace(u.PasswordHash),
        });
    }

    // POST: Account/UpdatePassword
    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult UpdatePassword(UpdatePasswordVM vm)
    {
        var u = db.Users.Find(User.GetUserId());
        if (u == null) return SignOutToLogin();

        var hasPassword = !string.IsNullOrWhiteSpace(u.PasswordHash);
        vm.HasPassword = hasPassword;

        if (hasPassword)
        {
            if (string.IsNullOrWhiteSpace(vm.Current))
            {
                ModelState.AddModelError(nameof(UpdatePasswordVM.Current), "Current password is required.");
            }
            else if (!hp.VerifyPassword(u.PasswordHash, vm.Current))
            {
                ModelState.AddModelError(nameof(UpdatePasswordVM.Current), "Current password is incorrect.");
            }
        }

        if (ModelState.IsValid)
        {
            u.PasswordHash = hp.HashPassword(vm.New);
            db.SaveChanges();

            TempData["Info"] = "Password updated successfully.";
            return RedirectToAction(nameof(UpdatePassword));
        }

        return View(vm);
    }

    // GET: Account/UpdateProfile
    [Authorize]
    public IActionResult UpdateProfile()
    {
        var u = db.Users.Find(User.GetUserId());
        if (u == null) return SignOutToLogin();

        var rawPhone = u is Student st ? st.Phone : u is Admin ad ? ad.Phone : "";
        var (countryCode, localNumber) = hp.SplitPhone(rawPhone);

        var vm = new UpdateProfileVM
        {
            Email = u.Email,
            Role = u.Role,
            Name = u.Name,
            PhoneCountry = countryCode,
            PhoneNumber = localNumber,
            PhotoURL = u.PhotoURL,
        };

        if (u is Student s)
        {
            vm.IdentifierLabel = "Student ID";
            vm.IdentifierValue = s.StudentNo;
            vm.Gender = s.Gender;
            vm.GraduationDate = s.GraduationDate;
        }
        else if (u is Admin a)
        {
            vm.IdentifierLabel = "Staff ID";
            vm.IdentifierValue = a.StaffNo ?? "-";
        }

        return View(vm);
    }

    // POST: Account/UpdateProfile
    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile(UpdateProfileVM vm)
    {
        var u = db.Users.Find(User.GetUserId());
        if (u == null) return SignOutToLogin();

        if (vm.Photo != null)
        {
            var err = hp.ValidatePhoto(vm.Photo);
            if (err != "") ModelState.AddModelError(nameof(UpdateProfileVM.Photo), err);
        }

        if (u is Student)
        {
            if (!vm.GraduationDate.HasValue)
            {
                ModelState.AddModelError(nameof(UpdateProfileVM.GraduationDate), "Expected Graduation Date is required.");
            }
        }

        if (ModelState.IsValid)
        {
            u.Name = vm.Name.Trim();
            var formattedPhone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber);

            if (u is Student s)
            {
                s.Phone = formattedPhone;
                // Gender can't be changed here: it decides which hostel blocks the student may live in
                if (vm.GraduationDate.HasValue) s.GraduationDate = vm.GraduationDate.Value;
            }
            else if (u is Admin a)
            {
                a.Phone = formattedPhone;
            }

            if (vm.Photo != null)
            {
                hp.DeletePhoto(u.PhotoURL, "photos");
                u.PhotoURL = hp.SavePhoto(vm.Photo, "photos");
            }

            db.SaveChanges();

            await hp.SignInAsync(u, rememberMe: false);

            TempData["Info"] = "Profile updated successfully.";
            return RedirectToAction(nameof(UpdateProfile));
        }

        vm.Email = u.Email;
        vm.Role = u.Role;
        vm.PhotoURL = u.PhotoURL;
        if (u is Student st)
        {
            vm.IdentifierLabel = "Student ID";
            vm.IdentifierValue = st.StudentNo;
            vm.Gender = st.Gender;
        }
        else if (u is Admin ad)
        {
            vm.IdentifierLabel = "Staff ID";
            vm.IdentifierValue = ad.StaffNo ?? "-";
        }

        return View(vm);
    }

    // GET: Account/ResetPassword
    public IActionResult ResetPassword()
    {
        return View(new ResetPasswordVM());
    }

    // POST: Account/ResetPassword
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordVM vm)
    {
        if (!ModelState.IsValid)
        {
            return View(vm);
        }

        if (!hp.IsEmailConfigured)
        {
            ModelState.AddModelError("", "Email service is not configured yet. Please add EMAIL_USERNAME and EMAIL_PASSWORD in your .env file.");
            return View(vm);
        }

        var email = vm.Email.Trim().ToLowerInvariant();
        var u = db.Users.FirstOrDefault(x => x.Email == email);

        // Too soon after the last reset email? Skip sending, but show the same message
        // below, so the page never reveals whether this email has an account.
        var tooSoon = u != null && WaitBeforeNextEmail(u.Id, "ResetPassword", TimeSpan.FromMinutes(30)) > TimeSpan.Zero;

        if (u != null && u.IsActive && !tooSoon)
        {
            var oldTokens = db.UserTokens
                .Where(t => t.UserId == u.Id && t.Purpose == "ResetPassword" && !t.IsUsed)
                .ToList();
            foreach (var old in oldTokens)
            {
                old.IsUsed = true;
            }

            var token = hp.GenerateToken();
            var tokenRow = new UserToken
            {
                UserId = u.Id,
                Code = token,
                Purpose = "ResetPassword",
                ExpiresAt = DateTime.Now.AddMinutes(30),
                IsUsed = false,
            };
            db.UserTokens.Add(tokenRow);
            db.SaveChanges();

            var resetUrl = Url.Action(
                nameof(ResetPasswordConfirm),
                "Account",
                new { email, token },
                Request.Scheme)!;

            var encodedName = WebUtility.HtmlEncode(u.Name);
            var encodedUrl = WebUtility.HtmlEncode(resetUrl);
            var body = $"""
                <div style="font-family:Segoe UI,Arial,sans-serif;max-width:520px;margin:auto;padding:24px;border:1px solid #e4e9f2;border-radius:12px;">
                    <h2 style="color:#16213e;margin-top:0;">Password Reset Request</h2>
                    <p>Hi {encodedName},</p>
                    <p>We received a request to reset your Student Hostel Management System (SHMS) password. Click the button below to set a new password (valid for 30 minutes):</p>
                    <p style="margin:24px 0;">
                        <a href="{encodedUrl}" style="background:#2f6fed;color:#ffffff;padding:12px 24px;border-radius:8px;text-decoration:none;font-weight:600;display:inline-block;">Reset Password</a>
                    </p>
                    <p style="font-size:13px;color:#6b7489;">Or copy and paste this link into your browser:<br/><a href="{encodedUrl}">{encodedUrl}</a></p>
                    <p style="font-size:12px;color:#6b7489;margin-bottom:0;">If you did not request a password reset, you can safely ignore this email.</p>
                </div>
                """;

            try
            {
                await hp.SendEmailAsync(u.Email, "SHMS - Reset Your Password", body);
            }
            catch (Exception ex)
            {
                tokenRow.IsUsed = true;
                db.SaveChanges();
                var detail = env.IsDevelopment() ? $" ({ex.Message})" : "";
                ModelState.AddModelError("", $"Failed to send reset email{detail}. Please check your SMTP settings and try again.");
                return View(vm);
            }
        }

        TempData["Info"] = $"If an account exists for that email, we've sent a password reset link. Didn't get it? Check your spam folder, or try again in {Describe(EmailCooldown)}.";
        return RedirectToAction(nameof(ResetPassword));
    }

    // GET: Account/ResetPasswordConfirm
    public IActionResult ResetPasswordConfirm(string? email, string? token)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            TempData["Info"] = "Invalid password reset link.";
            return RedirectToAction(nameof(Login));
        }

        var normEmail = email.Trim().ToLowerInvariant();
        var u = db.Users.FirstOrDefault(x => x.Email == normEmail);
        var valid = u != null && db.UserTokens.Any(t =>
            t.UserId == u.Id &&
            t.Code == token &&
            t.Purpose == "ResetPassword" &&
            !t.IsUsed &&
            t.ExpiresAt > DateTime.Now);

        if (!valid)
        {
            TempData["Info"] = "This password reset link is invalid or has expired.";
            return RedirectToAction(nameof(ResetPassword));
        }

        return View(new ResetPasswordConfirmVM
        {
            Email = normEmail,
            Token = token,
        });
    }

    // POST: Account/ResetPasswordConfirm
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ResetPasswordConfirm(ResetPasswordConfirmVM vm)
    {
        var normEmail = vm.Email.Trim().ToLowerInvariant();
        var u = db.Users.FirstOrDefault(x => x.Email == normEmail);
        var tokenRow = u == null ? null : db.UserTokens.FirstOrDefault(t =>
            t.UserId == u.Id &&
            t.Code == vm.Token &&
            t.Purpose == "ResetPassword" &&
            !t.IsUsed &&
            t.ExpiresAt > DateTime.Now);

        if (tokenRow == null || u == null || !u.IsActive)
        {
            ModelState.AddModelError("", "Reset token is invalid or has expired.");
        }

        if (ModelState.IsValid)
        {
            u!.PasswordHash = hp.HashPassword(vm.NewPassword);
            u.FailedLoginCount = 0;
            u.LockoutEnd = null;
            u.IsEmailVerified = true;
            tokenRow!.IsUsed = true;
            db.SaveChanges();

            TempData["Info"] = "Password has been reset. Please log in with your new password.";
            return RedirectToAction(nameof(Login));
        }

        return View(vm);
    }
}
