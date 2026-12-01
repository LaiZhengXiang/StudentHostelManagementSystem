using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace StudentHostelSystem.Controllers;

public class AccountController(DB db, Helper hp, IWebHostEnvironment env) : Controller
{
    // GET: Account/Login
    public IActionResult Login(string? returnURL)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }
        ViewBag.ReturnURL = returnURL;
        ViewBag.GoogleEnabled = hp.IsGoogleAuthConfigured;
        return View();
    }

    // POST: Account/Login
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginVM vm, string? returnURL)
    {
        var input = vm.EmailOrStudentId.Trim();
        User? u = null;
        if (input.Contains('@'))
        {
            u = db.Users.Find(input.ToLowerInvariant());
        }
        else if (Regex.IsMatch(input, @"^\d{7}$"))
        {
            var fullId = $"{input[..2]}PMR{input[2..]}";
            u = db.Students.FirstOrDefault(s => s.StudentId == fullId);
        }

        if (u == null)
        {
            ModelState.AddModelError("", "Invalid email / Student ID or password.");
        }
        else if (!u.IsActive)
        {
            ModelState.AddModelError("", "Your account is inactive. Please contact the hostel office.");
        }
        else if (string.IsNullOrWhiteSpace(u.Hash))
        {
            ModelState.AddModelError("", "This account uses Google Sign-In. Please click Continue with Google or use Forgot Password to set a password.");
        }
        else if (!hp.VerifyPassword(u.Hash, vm.Password))
        {
            ModelState.AddModelError("", "Invalid email / Student ID or password.");
        }

        if (ModelState.IsValid)
        {
            await hp.SignInAsync(u!.Email, u.Role, u.Name, vm.RememberMe);
            TempData["Info"] = $"Welcome back, {u.Name}!";

            if (!string.IsNullOrEmpty(returnURL) && Url.IsLocalUrl(returnURL))
            {
                return LocalRedirect(returnURL);
            }

            return RedirectToAction("Index", "Home");
        }

        ViewBag.ReturnURL = returnURL;
        ViewBag.GoogleEnabled = hp.IsGoogleAuthConfigured;
        return View(vm);
    }

    // GET / POST: Account/ExternalLogin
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
        if (string.IsNullOrEmpty(email))
        {
            await HttpContext.SignOutAsync("External");
            TempData["Info"] = "Google account did not provide an email address.";
            return RedirectToAction(nameof(Login));
        }

        var existing = db.Users.Find(email);
        if (existing != null)
        {
            await HttpContext.SignOutAsync("External");

            if (!existing.IsActive)
            {
                TempData["Info"] = "Your account is inactive. Please contact the hostel office.";
                return RedirectToAction(nameof(Login));
            }

            await hp.SignInAsync(existing.Email, existing.Role, existing.Name, rememberMe: true);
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

        if (ModelState.IsValid)
        {
            var studentId = hp.GenerateStudentId(db);
            var phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber);

            db.Students.Add(new Student
            {
                Email = verifiedEmail,
                StudentId = studentId,
                Name = vm.Name.Trim(),
                Gender = vm.Gender,
                Phone = phone,
                Hash = "",
                IsActive = true,
                CreatedAt = DateTime.Now,
            });

            db.SaveChanges();
            await HttpContext.SignOutAsync("External");
            await hp.SignInAsync(verifiedEmail, "Student", vm.Name.Trim(), rememberMe: true);

            TempData["Info"] = $"Google registration complete! Your Student ID is {studentId}.";
            return RedirectToAction("Index", "Home");
        }

        return View(vm);
    }

    // GET: Account/Logout
    public async Task<IActionResult> Logout()
    {
        await hp.SignOutAsync();
        TempData["Info"] = "You have been logged out.";
        return RedirectToAction("Index", "Home");
    }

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

    // GET: Account/CheckStudentId
    public bool CheckStudentId(string studentId, string? email)
    {
        if (string.IsNullOrWhiteSpace(studentId)) return true;
        var sid = studentId.Trim().ToUpperInvariant();
        var normEmail = email?.Trim().ToLowerInvariant();
        return !db.Students.Any(s => s.StudentId == sid && s.Email != normEmail);
    }

    // GET: Account/CheckStaffId
    public bool CheckStaffId(string staffId, string? email)
    {
        if (string.IsNullOrWhiteSpace(staffId)) return true;
        var sid = staffId.Trim().ToUpperInvariant();
        var normEmail = email?.Trim().ToLowerInvariant();
        return !db.Admins.Any(a => a.StaffId == sid && a.Email != normEmail);
    }

    // GET: Account/Register
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }
        ViewBag.GoogleEnabled = hp.IsGoogleAuthConfigured;
        return View(new RegisterVM());
    }

    // POST: Account/Register
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Register(RegisterVM vm)
    {
        var email = vm.Email.Trim().ToLowerInvariant();

        if (ModelState.IsValid(nameof(RegisterVM.Email)) &&
            db.Users.Any(u => u.Email == email))
        {
            ModelState.AddModelError(nameof(RegisterVM.Email), "Email is already registered.");
        }

        if (vm.Photo != null && ModelState.IsValid(nameof(RegisterVM.Photo)))
        {
            var err = hp.ValidatePhoto(vm.Photo);
            if (err != "") ModelState.AddModelError(nameof(RegisterVM.Photo), err);
        }

        if (ModelState.IsValid)
        {
            var sid = hp.GenerateStudentId(db);
            var photoUrl = vm.Photo != null ? hp.SavePhoto(vm.Photo, "photos") : null;

            db.Students.Add(new Student
            {
                Email = email,
                StudentId = sid,
                Name = vm.Name.Trim(),
                Gender = vm.Gender,
                Phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber),
                Hash = hp.HashPassword(vm.Password),
                PhotoURL = photoUrl,
                IsActive = true,
                CreatedAt = DateTime.Now,
            });
            db.SaveChanges();

            TempData["Info"] = $"Registration successful! Your Student ID is {sid}. Please log in.";
            return RedirectToAction(nameof(Login));
        }

        ViewBag.GoogleEnabled = hp.IsGoogleAuthConfigured;
        return View(vm);
    }

    // GET: Account/UpdatePassword
    [Authorize]
    public IActionResult UpdatePassword()
    {
        var u = db.Users.Find(User.Identity!.Name);
        if (u == null) return RedirectToAction(nameof(Logout));

        return View(new UpdatePasswordVM
        {
            HasPassword = !string.IsNullOrWhiteSpace(u.Hash),
        });
    }

    // POST: Account/UpdatePassword
    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult UpdatePassword(UpdatePasswordVM vm)
    {
        var u = db.Users.Find(User.Identity!.Name);
        if (u == null) return RedirectToAction(nameof(Logout));

        var hasPassword = !string.IsNullOrWhiteSpace(u.Hash);
        vm.HasPassword = hasPassword;

        if (hasPassword)
        {
            if (string.IsNullOrWhiteSpace(vm.Current))
            {
                ModelState.AddModelError(nameof(UpdatePasswordVM.Current), "Current password is required.");
            }
            else if (!hp.VerifyPassword(u.Hash, vm.Current))
            {
                ModelState.AddModelError(nameof(UpdatePasswordVM.Current), "Current password is incorrect.");
            }
        }

        if (ModelState.IsValid)
        {
            u.Hash = hp.HashPassword(vm.New);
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
        var u = db.Users.Find(User.Identity!.Name);
        if (u == null) return RedirectToAction(nameof(Logout));

        var (countryCode, localNumber) = hp.SplitPhone(u.Phone);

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
            vm.IdentifierValue = s.StudentId;
            vm.Gender = s.Gender;
        }
        else if (u is Admin a)
        {
            vm.IdentifierLabel = "Staff ID";
            vm.IdentifierValue = a.StaffId ?? "-";
        }

        return View(vm);
    }

    // POST: Account/UpdateProfile
    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile(UpdateProfileVM vm)
    {
        var u = db.Users.Find(User.Identity!.Name);
        if (u == null) return RedirectToAction(nameof(Logout));

        if (vm.Photo != null)
        {
            var err = hp.ValidatePhoto(vm.Photo);
            if (err != "") ModelState.AddModelError(nameof(UpdateProfileVM.Photo), err);
        }

        if (u is Student && string.IsNullOrEmpty(vm.Gender))
        {
            ModelState.AddModelError(nameof(UpdateProfileVM.Gender), "Please select Gender.");
        }

        if (ModelState.IsValid)
        {
            u.Name = vm.Name.Trim();
            u.Phone = hp.FormatPhone(vm.PhoneCountry, vm.PhoneNumber);

            if (u is Student s && vm.Gender is "M" or "F")
            {
                s.Gender = vm.Gender;
            }

            if (vm.Photo != null)
            {
                hp.DeletePhoto(u.PhotoURL, "photos");
                u.PhotoURL = hp.SavePhoto(vm.Photo, "photos");
            }

            db.SaveChanges();

            await hp.SignInAsync(u.Email, u.Role, u.Name, rememberMe: false);

            TempData["Info"] = "Profile updated successfully.";
            return RedirectToAction(nameof(UpdateProfile));
        }

        vm.Email = u.Email;
        vm.Role = u.Role;
        vm.PhotoURL = u.PhotoURL;
        if (u is Student st)
        {
            vm.IdentifierLabel = "Student ID";
            vm.IdentifierValue = st.StudentId;
        }
        else if (u is Admin ad)
        {
            vm.IdentifierLabel = "Staff ID";
            vm.IdentifierValue = ad.StaffId ?? "-";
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
        var u = db.Users.Find(email);

        if (u != null && u.IsActive)
        {
            var oldTokens = db.UserTokens
                .Where(t => t.Email == email && t.Purpose == "ResetPassword" && !t.IsUsed)
                .ToList();
            foreach (var old in oldTokens)
            {
                old.IsUsed = true;
            }

            var token = hp.GenerateToken();
            var tokenRow = new UserToken
            {
                Email = email,
                Token = token,
                Purpose = "ResetPassword",
                ExpiresAt = DateTime.Now.AddMinutes(30),
                IsUsed = false,
                CreatedAt = DateTime.Now,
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

        TempData["Info"] = "If an active account exists for that email, a password reset link has been sent to your inbox.";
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
        var valid = db.UserTokens.Any(t =>
            t.Email == normEmail &&
            t.Token == token &&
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
        var tokenRow = db.UserTokens.FirstOrDefault(t =>
            t.Email == normEmail &&
            t.Token == vm.Token &&
            t.Purpose == "ResetPassword" &&
            !t.IsUsed &&
            t.ExpiresAt > DateTime.Now);

        if (tokenRow == null)
        {
            ModelState.AddModelError("", "Reset token is invalid or has expired.");
        }

        var u = db.Users.Find(normEmail);
        if (u == null || !u.IsActive)
        {
            ModelState.AddModelError("", "Account not found or inactive.");
        }

        if (ModelState.IsValid)
        {
            u!.Hash = hp.HashPassword(vm.NewPassword);
            tokenRow!.IsUsed = true;
            db.SaveChanges();

            TempData["Info"] = "Password has been reset. Please log in with your new password.";
            return RedirectToAction(nameof(Login));
        }

        return View(vm);
    }
}
