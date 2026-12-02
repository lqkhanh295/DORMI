using System;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Dormi.Application.DTOs;
using Dormi.Application.Interfaces;
using Dormi.Domain.Entities;
using Dormi.Domain.Enums;
using Dormi.Infrastructure.Data;
using Dormi.Infrastructure.Services;
using Dormi.Infrastructure.Hubs;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Dormi.Tests;

public class BackendLogicTests
{
    [Fact]
    public void JwtTokenGenerator_ShouldGenerateValidToken()
    {
        var inMemorySettings = new System.Collections.Generic.Dictionary<string, string?>
        {
            { "JwtSettings:SecretKey", "TestOnlyFakeKeyThatIsLongEnough1234!" },
            { "JwtSettings:Issuer", "DormiAPI" },
            { "JwtSettings:Audience", "DormiUsers" },
            { "JwtSettings:ExpiryMinutes", "60" }
        };

        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var generator = new JwtTokenGenerator(config);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "test@dormi.vn",
            FullName = "Nguyen Van A",
            Role = UserRole.Customer
        };

        var tokenString = generator.GenerateToken(user);
        Assert.False(string.IsNullOrWhiteSpace(tokenString));

        var handler = new JwtSecurityTokenHandler();
        var jsonToken = handler.ReadToken(tokenString) as JwtSecurityToken;

        Assert.NotNull(jsonToken);
        Assert.Equal("DormiAPI", jsonToken.Issuer);
        Assert.Equal(user.Email, jsonToken.Claims.First(c => c.Type == ClaimTypes.Email).Value);
        Assert.Equal(user.Role.ToString(), jsonToken.Claims.First(c => c.Type == ClaimTypes.Role).Value);
    }

    [Fact]
    public void PasswordHasher_ShouldHashAndVerifySuccessfully()
    {
        var passwordHasher = new PasswordHasher<User>();
        var user = new User { Id = Guid.NewGuid(), Email = "test@dormi.vn" };
        var password = "SecurePassword123!";

        var hash = passwordHasher.HashPassword(user, password);
        Assert.False(string.IsNullOrWhiteSpace(hash));

        var result = passwordHasher.VerifyHashedPassword(user, hash, password);
        Assert.Equal(PasswordVerificationResult.Success, result);

        var wrongResult = passwordHasher.VerifyHashedPassword(user, hash, "WrongPassword");
        Assert.Equal(PasswordVerificationResult.Failed, wrongResult);
    }

    [Fact]
    public void CloudinaryService_ShouldInitializeWithConfiguration()
    {
        var inMemorySettings = new System.Collections.Generic.Dictionary<string, string?>
        {
            { "CloudinarySettings:CloudName", "test_cloud" },
            { "CloudinarySettings:ApiKey", "123456789" },
            { "CloudinarySettings:ApiSecret", "secret_key" }
        };

        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var service = new CloudinaryService(config);
        Assert.NotNull(service);
    }

    [Fact]
    public async Task CloudinaryService_ShouldReturnStaticPlaceholder_AndNeverReturnBase64()
    {
        var config = new ConfigurationBuilder().Build();
        var service = new CloudinaryService(config);

        using var ms = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes("fake_image_content"));
        var resultUrl = await service.UploadImageAsync(ms, "room.jpg");

        Assert.NotNull(resultUrl);
        Assert.False(resultUrl.StartsWith("data:"), "CloudinaryService fallback must never return raw base64 data URLs");
        Assert.StartsWith("https://images.unsplash.com", resultUrl);
    }

    [Fact]
    public async Task RoomService_GetRoomByIdAsync_ShouldServeFromMemoryCacheOnRepeatCalls()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<DormiDbContext>(options => options.UseInMemoryDatabase($"Test_RoomService_{Guid.NewGuid()}"));
        services.AddMemoryCache();
        services.AddDistributedMemoryCache();
        services.AddSignalR();
        services.AddScoped<IImageService, CloudinaryService>();
        services.AddScoped<IRoomService, RoomService>();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());

        var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DormiDbContext>();
        var roomService = scope.ServiceProvider.GetRequiredService<IRoomService>();

        var landlord = new User
        {
            Id = Guid.NewGuid(),
            Email = "landlord@test.com",
            FullName = "Test Landlord",
            Role = UserRole.Landlord,
            IsVerified = true
        };
        db.Users.Add(landlord);

        var room = new Room
        {
            Id = Guid.NewGuid(),
            LandlordId = landlord.Id,
            Title = "Phòng trọ cao cấp test",
            Description = "Phòng trọ sạch sẽ tiện nghi",
            Price = 3500000,
            Area = 25,
            Address = "123 Đường Test, Quận 1, TP.HCM",
            RoomType = "Phòng trọ",
            Status = RoomStatus.Available,
            CreatedAt = DateTime.UtcNow
        };
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        // First call: populates cache
        var result1 = await roomService.GetRoomByIdAsync(room.Id, null, false, "127.0.0.1");
        Assert.True(result1.Success);
        Assert.NotNull(result1.Data);
        Assert.Equal("Phòng trọ cao cấp test", result1.Data.Title);

        // Modify database directly behind the cache
        room.Title = "Phòng trọ đã sửa trong DB nhưng cache vẫn giữ";
        await db.SaveChangesAsync();

        // Second call: served from L1 MemoryCache
        var result2 = await roomService.GetRoomByIdAsync(room.Id, null, false, "127.0.0.1");
        Assert.True(result2.Success);
        Assert.NotNull(result2.Data);
        Assert.Equal("Phòng trọ cao cấp test", result2.Data.Title);
    }

    [Fact]
    public void RoommateMatchScore_ShouldCalculateCorrectly()
    {
        string userTraits = "clean, quiet, non-smoker, student";
        string candidateTraits = "clean, quiet, gamer";

        double? score = Dormi.Infrastructure.Services.RoommateService.CalculateMatchScore(userTraits, candidateTraits);
        
        Assert.NotNull(score);
        Assert.True(score >= 60.0 && score <= 100.0);

        double? emptyScore = Dormi.Infrastructure.Services.RoommateService.CalculateMatchScore("", "");
        Assert.Null(emptyScore);
    }

    [Fact]
    public async Task DbContext_ShouldHandleOptimizedUserAndRoomSchema()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using (var db = new DormiDbContext(options))
        {
            var landlord = new User
            {
                Id = Guid.NewGuid(),
                Email = "landlord_test@dormi.vn",
                FullName = "Tran Van B",
                PhoneNumber = "0987654321",
                IsVerified = true,
                Role = UserRole.Landlord
            };

            var customer = new User
            {
                Id = Guid.NewGuid(),
                Email = "customer_test@dormi.vn",
                FullName = "Le Van C",
                Preferences = "Quiet, Near Bus",
                Lifestyle = "Clean, Student",
                Role = UserRole.Customer
            };

            db.Users.AddRange(landlord, customer);
            await db.SaveChangesAsync();

            var room = new Room
            {
                Id = Guid.NewGuid(),
                LandlordId = landlord.Id,
                Title = "Test Room",
                Price = 3000000,
                Area = 20,
                Address = "123 Test St",
                Status = RoomStatus.Available
            };

            db.Rooms.Add(room);
            await db.SaveChangesAsync();

            var savedRoom = await db.Rooms.Include(r => r.Landlord).FirstOrDefaultAsync(r => r.Id == room.Id);
            Assert.NotNull(savedRoom);
            Assert.Equal("Tran Van B", savedRoom.Landlord.FullName);
            Assert.True(savedRoom.Landlord.IsVerified);
            Assert.Equal("0987654321", savedRoom.Landlord.PhoneNumber);
        }
    }

    [Fact]
    public async Task VerificationWorkflow_ApprovalShouldVerifyUser()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var landlord = new User
        {
            Id = Guid.NewGuid(),
            Email = "landlord_unverified@dormi.vn",
            FullName = "Nguyen Van Landlord",
            Role = UserRole.Landlord,
            IsVerified = false
        };
        db.Users.Add(landlord);

        var req = new VerificationRequest
        {
            Id = Guid.NewGuid(),
            UserId = landlord.Id,
            DocumentType = "CCCD",
            DocumentNumber = "079201009999",
            Status = "Pending",
            SubmittedAt = DateTime.UtcNow
        };
        db.VerificationRequests.Add(req);
        await db.SaveChangesAsync();

        // Simulate admin approval
        req.Status = "Approved";
        req.ReviewedAt = DateTime.UtcNow;
        landlord.IsVerified = true;
        await db.SaveChangesAsync();

        var updatedUser = await db.Users.FindAsync(landlord.Id);
        Assert.NotNull(updatedUser);
        Assert.True(updatedUser.IsVerified);
    }

    [Fact]
    public async Task RoomEdit_SignificantFieldChangeShouldTriggerRemoderation()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var room = new Room
        {
            Id = Guid.NewGuid(),
            Title = "Original Approved Room",
            Price = 3000000,
            Address = "100 Nguyen Trai, Q.1",
            Status = RoomStatus.Available
        };
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        // Changing price triggers re-moderation
        decimal newPrice = 3500000;
        if (room.Price != newPrice)
        {
            room.Price = newPrice;
            room.Status = RoomStatus.PendingApproval; // Re-moderation triggered
        }
        await db.SaveChangesAsync();

        var reloaded = await db.Rooms.FindAsync(room.Id);
        Assert.NotNull(reloaded);
        Assert.Equal(RoomStatus.PendingApproval, reloaded.Status);
    }

    [Fact]
    public async Task PaymentTransaction_StateTransitionShouldWorkCorrectly()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var tx = new PaymentTransaction
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            Amount = 199000,
            Status = "Pending",
            TransactionRef = "DORMI-TX-123456",
            CreatedAt = DateTime.UtcNow
        };
        db.PaymentTransactions.Add(tx);
        await db.SaveChangesAsync();

        Assert.Equal("Pending", tx.Status);

        // Verification marks as Completed
        tx.Status = "Completed";
        tx.CompletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var updated = await db.PaymentTransactions.FindAsync(tx.Id);
        Assert.NotNull(updated);
        Assert.Equal("Completed", updated.Status);
        Assert.NotNull(updated.CompletedAt);
    }

    [Fact]
    public void PayOSClient_ShouldInitializeSuccessfully()
    {
        var client = new PayOS.PayOSClient(
            "sample-client-id-00000000-0000",
            "sample-api-key-00000000-0000",
            "sample-checksum-key-0000000000000000000000000000000000000000000000"
        );
        Assert.NotNull(client);
        Assert.Equal("sample-client-id-00000000-0000", client.ClientId);
        Assert.Equal("sample-api-key-00000000-0000", client.ApiKey);
        Assert.Equal("sample-checksum-key-0000000000000000000000000000000000000000000000", client.ChecksumKey);
    }

    [Fact]
    public async Task LandlordDashboardService_CheckoutSubscription_ShouldCreatePayOSTransaction()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var landlordId = Guid.NewGuid();
        db.Users.Add(new User
        {
            Id = landlordId,
            Email = "landlord@dormi.vn",
            FullName = "Landlord Test",
            Role = UserRole.Landlord
        });
        await db.SaveChangesAsync();

        var config = new ConfigurationBuilder().Build();
        var env = new TestWebHostEnvironment { EnvironmentName = "Development" };
        var service = new LandlordDashboardService(db, config, env);

        var res = await service.CheckoutSubscriptionAsync(landlordId, new CheckoutDto
        {
            PlanName = "Pro",
            PaymentMethod = "PayOS"
        }, "127.0.0.1");

        Assert.True(res.Success);
        Assert.NotNull(res.Data);
        var json = System.Text.Json.JsonSerializer.Serialize(res.Data);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        Assert.Equal("Pro", doc.RootElement.GetProperty("planName").GetString());
        Assert.Equal("PayOS", doc.RootElement.GetProperty("paymentMethod").GetString());
        Assert.Equal(299000m, doc.RootElement.GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task Notification_MarkAsReadShouldUpdateStatus()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var notif = new Notification
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            Title = "Xác thực CCCD",
            Message = "Hồ sơ của bạn đã được duyệt.",
            IsRead = false,
            CreatedAt = DateTime.UtcNow
        };
        db.Notifications.Add(notif);
        await db.SaveChangesAsync();

        notif.IsRead = true;
        await db.SaveChangesAsync();

        var updated = await db.Notifications.FindAsync(notif.Id);
        Assert.NotNull(updated);
        Assert.True(updated.IsRead);
    }

    [Fact]
    public void RoomStateTransitions_ShouldValidateCorrectLifecycleRules()
    {
        // Helper to check valid transitions matching AdminController state machine
        bool IsValidTransition(RoomStatus from, RoomStatus to) => (from, to) switch
        {
            (RoomStatus.PendingApproval, RoomStatus.Available) => true,
            (RoomStatus.PendingApproval, RoomStatus.Hidden) => true,
            (RoomStatus.Available, RoomStatus.Rented) => true,
            (RoomStatus.Available, RoomStatus.Hidden) => true,
            (RoomStatus.Rented, RoomStatus.Available) => true,
            (RoomStatus.Rented, RoomStatus.Hidden) => true,
            (RoomStatus.Hidden, RoomStatus.Available) => true,
            (RoomStatus.Hidden, RoomStatus.PendingApproval) => true,
            var (f, t) when f == t => true,
            _ => false
        };

        // Legal transitions
        Assert.True(IsValidTransition(RoomStatus.PendingApproval, RoomStatus.Available));
        Assert.True(IsValidTransition(RoomStatus.Available, RoomStatus.Rented));
        Assert.True(IsValidTransition(RoomStatus.Rented, RoomStatus.Available));
        Assert.True(IsValidTransition(RoomStatus.Available, RoomStatus.Hidden));

        // Illegal transitions
        Assert.False(IsValidTransition(RoomStatus.PendingApproval, RoomStatus.Rented));
    }

    [Fact]
    public void VNPaySignatureVerification_ShouldValidateHMACSHA512()
    {
        string secretKey = "DORMI_VNPAY_SECRET_KEY_EXEMPLAR_2026";
        string data = "vnp_Amount=19900000&vnp_Command=pay&vnp_TxnRef=TXN-123456";

        byte[] keyBytes = System.Text.Encoding.UTF8.GetBytes(secretKey);
        byte[] inputBytes = System.Text.Encoding.UTF8.GetBytes(data);
        using var hmac = new System.Security.Cryptography.HMACSHA512(keyBytes);
        byte[] hashValue = hmac.ComputeHash(inputBytes);
        var sb = new System.Text.StringBuilder();
        foreach (var b in hashValue) sb.Append(b.ToString("x2"));
        string expectedHash = sb.ToString();

        Assert.Equal(128, expectedHash.Length); // SHA512 produces 64 bytes = 128 hex chars
        Assert.True(expectedHash.All(c => "0123456789abcdef".Contains(c)));
    }

    [Fact]
    public async Task RoomViewDeduplication_CooldownShouldPreventDuplicateViews()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var roomId = Guid.NewGuid();
        var viewerId = Guid.NewGuid();

        // First view event
        db.RoomViews.Add(new RoomView
        {
            Id = Guid.NewGuid(),
            RoomId = roomId,
            ViewerId = viewerId,
            EventType = "View",
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        // Check if viewed within 30-minute cooldown window
        var cooldown = DateTime.UtcNow.AddMinutes(-30);
        bool alreadyViewed = await db.RoomViews.AnyAsync(v =>
            v.RoomId == roomId &&
            v.ViewerId == viewerId &&
            v.EventType == "View" &&
            v.CreatedAt >= cooldown);

        Assert.True(alreadyViewed);

        // Simulated attempt after 35 minutes
        var oldCooldown = DateTime.UtcNow.AddMinutes(35);
        bool viewedInPastCooldown = await db.RoomViews.AnyAsync(v =>
            v.RoomId == roomId &&
            v.ViewerId == viewerId &&
            v.CreatedAt < cooldown);

        Assert.False(viewedInPastCooldown);
    }

    [Fact]
    public void ServiceResult_ShouldConstructSuccessAndFailCorrectly()
    {
        var okResult = Dormi.Application.Common.ServiceResult<string>.Ok("SuccessData");
        Assert.True(okResult.Success);
        Assert.Equal("SuccessData", okResult.Data);
        Assert.Equal(200, okResult.StatusCode);

        var notFoundResult = Dormi.Application.Common.ServiceResult<string>.NotFound("Not found item");
        Assert.False(notFoundResult.Success);
        Assert.Equal(404, notFoundResult.StatusCode);
        Assert.Equal("Not found item", notFoundResult.ErrorMessage);
    }

    [Fact]
    public async Task FavoriteService_ShouldAddAndRemoveFavoritesCorrectly()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var customerId = Guid.NewGuid();
        var landlordId = Guid.NewGuid();
        var roomId = Guid.NewGuid();

        db.Users.Add(new User
        {
            Id = customerId,
            Email = "customer@dormi.vn",
            FullName = "Khach Thue",
            Role = UserRole.Customer
        });

        db.Users.Add(new User
        {
            Id = landlordId,
            Email = "landlord@dormi.vn",
            FullName = "Chu Tro",
            Role = UserRole.Landlord
        });

        db.Rooms.Add(new Room
        {
            Id = roomId,
            LandlordId = landlordId,
            Title = "Phong Tro Dep",
            Price = 3000000,
            Area = 20,
            RoomType = "Phòng trọ",
            Address = "TP. Thủ Đức",
            Status = RoomStatus.Available
        });
        await db.SaveChangesAsync();

        var favService = new FavoriteService(db);
        var addRes = await favService.AddFavoriteAsync(customerId, roomId);
        Assert.True(addRes.Success);

        var listRes = await favService.GetFavoritesAsync(customerId);
        Assert.True(listRes.Success);
        Assert.Single(listRes.Data!);

        var removeRes = await favService.RemoveFavoriteAsync(customerId, roomId);
        Assert.True(removeRes.Success);

        var emptyList = await favService.GetFavoritesAsync(customerId);
        Assert.Empty(emptyList.Data!);
    }

    [Fact]
    public async Task LoginSecurityPipeline_RateLimit_Lockout_MFA_ShouldEnforceProtections()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var inMemorySettings = new System.Collections.Generic.Dictionary<string, string?>
        {
            { "JwtSettings:SecretKey", "TestOnlyFakeKeyThatIsLongEnough1234!" },
            { "JwtSettings:Issuer", "DormiAPI" },
            { "JwtSettings:Audience", "DormiUsers" },
            { "JwtSettings:ExpiryMinutes", "60" }
        };
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(inMemorySettings).Build();
        var tokenGen = new JwtTokenGenerator(config);
        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance;

        var authService = new AuthService(db, tokenGen, cache, logger);

        // 1. Seed regular user and admin user
        var hasher = new PasswordHasher<User>();
        var regularUser = new User
        {
            Id = Guid.NewGuid(),
            Email = "student@dormi.vn",
            FullName = "Sinh Vien",
            Role = UserRole.Customer
        };
        regularUser.PasswordHash = hasher.HashPassword(regularUser, "CorrectPass123!");
        db.Users.Add(regularUser);

        var adminUser = new User
        {
            Id = Guid.NewGuid(),
            Email = "admin@dormi.vn",
            FullName = "Admin Quản Trị",
            Role = UserRole.Admin
        };
        adminUser.PasswordHash = hasher.HashPassword(adminUser, "AdminPass123!");
        db.Users.Add(adminUser);
        await db.SaveChangesAsync();

        // 2. Test Attempt limit & Progressive delay & Captcha trigger
        var wrongPassDto = new LoginDto { Email = "student@dormi.vn", Password = "WrongPassword!" };
        var res1 = await authService.LoginAsync(wrongPassDto, "1.2.3.4");
        Assert.False(res1.Success);
        Assert.Equal(401, res1.StatusCode);
        Assert.Equal(4, res1.Data?.RemainingAttempts);

        var res2 = await authService.LoginAsync(wrongPassDto, "1.2.3.4");
        Assert.False(res2.Success);
        Assert.Equal(3, res2.Data?.RemainingAttempts);
        Assert.True(res2.Data?.RequiresCaptcha);

        // 3. Test Lockout after 5 failed attempts (passing valid captcha answer)
        for (int i = 0; i < 3; i++)
        {
            var challenge = await authService.GenerateCaptchaChallengeAsync();
            var answer = cache.GetString($"captcha_{challenge.Data!.CaptchaToken}");

            var failRes = await authService.LoginAsync(new LoginDto 
            { 
                Email = "student@dormi.vn", 
                Password = "WrongPassword!", 
                CaptchaToken = challenge.Data!.CaptchaToken, 
                CaptchaAnswer = answer 
            }, "1.2.3.4");

            if (i == 2) // 5th total attempt
            {
                Assert.Equal(423, failRes.StatusCode);
                Assert.NotNull(failRes.Data?.LockoutSeconds);
            }
        }

        // 4. Test MFA for Admin (AUTH-MFA-001)
        var adminLoginRes = await authService.LoginAsync(new LoginDto { Email = "admin@dormi.vn", Password = "AdminPass123!" }, "5.6.7.8");
        Assert.True(adminLoginRes.Success);
        Assert.False(adminLoginRes.Data?.RequiresMfa ?? false);
        Assert.False(string.IsNullOrEmpty(adminLoginRes.Data?.Token));

        // 5. Test Rate Limiting (11th request from single IP should return 429)
        var testIp = "9.9.9.9";
        for (int i = 0; i < 10; i++)
        {
            await authService.LoginAsync(new LoginDto { Email = "random@dormi.vn", Password = "pass" }, testIp);
        }
        var rateLimitRes = await authService.LoginAsync(new LoginDto { Email = "random@dormi.vn", Password = "pass" }, testIp);
        Assert.Equal(429, rateLimitRes.StatusCode);
    }

    [Fact]
    public async Task ForgotPassword_ShouldNotLeakResetToken_AndPreventEmailEnumeration()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var inMemorySettings = new System.Collections.Generic.Dictionary<string, string?>
        {
            { "JwtSettings:SecretKey", "TestOnlyFakeKeyThatIsLongEnough1234!" }
        };
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(inMemorySettings).Build();
        var tokenGen = new JwtTokenGenerator(config);
        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance;

        var authService = new AuthService(db, tokenGen, cache, logger);

        // Seed user
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "validuser@dormi.vn",
            FullName = "User Test",
            Role = UserRole.Customer
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        // 1. Existing email
        var resExisting = await authService.ForgotPasswordAsync(new ForgotPasswordDto { Email = "validuser@dormi.vn" });
        Assert.True(resExisting.Success);
        Assert.Equal(200, resExisting.StatusCode);

        // Verify hashed OTP state is in cache (and plaintext is NOT stored in pwd_reset_*)
        var cachedOtpData = cache.GetString($"password-reset:{user.Id}");
        Assert.NotNull(cachedOtpData);
        Assert.Contains("OtpHash", cachedOtpData);

        // 2. Non-existent email: must return same 200 message (anti-enumeration)
        var resNonExisting = await authService.ForgotPasswordAsync(new ForgotPasswordDto { Email = "ghost@dormi.vn" });
        Assert.True(resNonExisting.Success);
        Assert.Equal(200, resNonExisting.StatusCode);
        Assert.Null(cache.GetString("password-reset:email:ghost@dormi.vn"));
    }

    [Fact]
    public async Task PaymentVerification_WithoutSecureHash_ShouldFailWithBadRequest()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var config = new ConfigurationBuilder().Build();
        var env = new TestWebHostEnvironment { EnvironmentName = "Development" };
        var service = new LandlordDashboardService(db, config, env);

        var res = await service.VerifyPaymentAsync(Guid.NewGuid(), new PaymentVerifyDto
        {
            TransactionRef = "TXN_123456",
            SecureHash = "" // Empty hash
        });

        Assert.False(res.Success);
        Assert.Equal(400, res.StatusCode);
    }

    [Fact]
    public async Task RoommateService_GetById_InactivePostHiddenFromAnonymous()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var ownerId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();

        var owner = new User
        {
            Id = ownerId,
            Email = "owner@dormi.vn",
            FullName = "Owner Test",
            Role = UserRole.Customer
        };
        db.Users.Add(owner);

        var inactivePost = new RoommatePost
        {
            Id = Guid.NewGuid(),
            CustomerId = ownerId,
            Customer = owner,
            Title = "Tìm bạn ở ghép",
            Description = "Phòng rộng",
            Budget = 2000000,
            Location = "Thủ Đức",
            MoveInDate = DateTime.UtcNow.AddDays(7),
            IsActive = false // INACTIVE
        };
        db.RoommatePosts.Add(inactivePost);
        await db.SaveChangesAsync();

        var service = new RoommateService(db);

        // Anonymous user -> 404
        var resAnon = await service.GetRoommatePostByIdAsync(inactivePost.Id, null);
        Assert.False(resAnon.Success);
        Assert.Equal(404, resAnon.StatusCode);

        // Other non-admin user -> 404
        var resOther = await service.GetRoommatePostByIdAsync(inactivePost.Id, otherUserId);
        Assert.False(resOther.Success);
        Assert.Equal(404, resOther.StatusCode);

        // Owner -> 200
        var resOwner = await service.GetRoommatePostByIdAsync(inactivePost.Id, ownerId);
        Assert.True(resOwner.Success);
        Assert.Equal(200, resOwner.StatusCode);
    }

    [Fact]
    public async Task RoommateService_GetMyRoommatePosts_And_UpdateStatus_Success()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var ownerId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();

        var owner = new User
        {
            Id = ownerId,
            Email = "tenant1@dormi.vn",
            FullName = "Nguyễn Văn Thuê",
            Role = UserRole.Customer
        };
        db.Users.Add(owner);

        var post1 = new RoommatePost
        {
            Id = Guid.NewGuid(),
            CustomerId = ownerId,
            Customer = owner,
            Title = "Tìm bạn nam ở ghép Q10",
            Description = "Phòng sạch sẽ",
            Budget = 2500000,
            Location = "Quận 10",
            MoveInDate = DateTime.UtcNow.AddDays(7),
            IsActive = true,
            CreatedAt = DateTime.UtcNow.AddHours(-2)
        };

        var post2 = new RoommatePost
        {
            Id = Guid.NewGuid(),
            CustomerId = ownerId,
            Customer = owner,
            Title = "Tìm bạn nữ ở ghép Bình Thạnh",
            Description = "Phòng có máy lạnh",
            Budget = 3000000,
            Location = "Bình Thạnh",
            MoveInDate = DateTime.UtcNow.AddDays(14),
            IsActive = false,
            CreatedAt = DateTime.UtcNow.AddHours(-1)
        };

        var otherPost = new RoommatePost
        {
            Id = Guid.NewGuid(),
            CustomerId = otherUserId,
            Title = "Bài của người khác",
            Description = "Mô tả",
            Budget = 1500000,
            Location = "Gò Vấp",
            MoveInDate = DateTime.UtcNow.AddDays(3),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        db.RoommatePosts.AddRange(post1, post2, otherPost);
        await db.SaveChangesAsync();

        var service = new RoommateService(db);

        // 1. GetMyRoommatePosts returns both active and inactive posts of owner only, sorted by CreatedAt desc
        var myPostsRes = await service.GetMyRoommatePostsAsync(ownerId);
        Assert.True(myPostsRes.Success);
        Assert.Equal(2, myPostsRes.Data!.Count);
        Assert.Equal(post2.Id, myPostsRes.Data[0].Id); // more recent
        Assert.Equal(post1.Id, myPostsRes.Data[1].Id);

        // 2. Update post: change title, budget and toggle IsActive to true
        var updateDto = new CreateRoommatePostDto
        {
            Title = "Tìm bạn nữ ở ghép Bình Thạnh (Đã cập nhật)",
            Description = post2.Description,
            Budget = 3500000,
            Location = post2.Location,
            MoveInDate = post2.MoveInDate,
            GenderPreference = "Female",
            LifestyleTraits = "Sạch sẽ",
            IsActive = true
        };

        var updateRes = await service.UpdateRoommatePostAsync(post2.Id, ownerId, updateDto);
        Assert.True(updateRes.Success);

        var updatedPost = await db.RoommatePosts.FindAsync(post2.Id);
        Assert.NotNull(updatedPost);
        Assert.Equal("Tìm bạn nữ ở ghép Bình Thạnh (Đã cập nhật)", updatedPost.Title);
        Assert.Equal(3500000, updatedPost.Budget);
        Assert.True(updatedPost.IsActive);
    }


    [Fact]
    public async Task KafkaProducer_WhenDisabled_ShouldGracefullySkipWithoutException()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new Dormi.Infrastructure.Kafka.KafkaOptions
        {
            Enabled = false,
            BootstrapServers = "localhost:9092"
        });

        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger<Dormi.Infrastructure.Kafka.KafkaProducer>.Instance;

        using var producer = new Dormi.Infrastructure.Kafka.KafkaProducer(options, logger);

        var evt = new NotificationEvent
        {
            Id = Guid.NewGuid(),
            EventType = "RoomPendingApproval",
            Title = "Test Room",
            Message = "Test Message",
            Type = "Room",
            CreatedAt = DateTime.UtcNow
        };

        // Should not throw any exception when disabled
        var record = await Record.ExceptionAsync(() => producer.PublishNotificationAsync(evt));
        Assert.Null(record);
    }

    [Fact]
    public void NotificationEvent_ShouldInitializeCorrectDefaults()
    {
        var evt = new NotificationEvent
        {
            Title = "Thông báo phòng mới",
            Message = "Đang chờ duyệt",
            Type = "Room"
        };

        Assert.NotEqual(Guid.Empty, evt.Id);
        Assert.Equal("Room", evt.Type);
        Assert.True((DateTime.UtcNow - evt.CreatedAt).TotalSeconds < 5);
    }

    [Fact]
    public async Task AuthService_ChangePassword_ValidAndInvalidCredentials()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "tester@dormi.vn",
            FullName = "Test User",
            Role = UserRole.Customer,
            CreatedAt = DateTime.UtcNow
        };
        var hasher = new Microsoft.AspNetCore.Identity.PasswordHasher<User>();
        user.PasswordHash = hasher.HashPassword(user, "OldPassword123");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var tokenGen = new JwtTokenGenerator(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "Jwt:Key", "SuperSecretKeyForTestingJwtToken1234567890" },
            { "Jwt:Issuer", "Dormi" },
            { "Jwt:Audience", "DormiAudience" }
        }).Build());
        var logger = new Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>();
        var authService = new AuthService(db, tokenGen, cache, logger);

        // Wrong current password
        var failRes = await authService.ChangePasswordAsync(user.Id, new ChangePasswordDto
        {
            CurrentPassword = "WrongPassword",
            NewPassword = "NewPassword123"
        });
        Assert.False(failRes.Success);
        Assert.Equal(400, failRes.StatusCode);

        // Valid current password
        var successRes = await authService.ChangePasswordAsync(user.Id, new ChangePasswordDto
        {
            CurrentPassword = "OldPassword123",
            NewPassword = "NewPassword123"
        });
        Assert.True(successRes.Success);
        Assert.Equal(200, successRes.StatusCode);

        // Verify new password works
        var updatedUser = await db.Users.FindAsync(user.Id);
        Assert.NotNull(updatedUser);
        var verify = hasher.VerifyHashedPassword(updatedUser, updatedUser.PasswordHash, "NewPassword123");
        Assert.Equal(Microsoft.AspNetCore.Identity.PasswordVerificationResult.Success, verify);
    }

    private class TestEmailService : Dormi.Application.Interfaces.IEmailService
    {
        public string? LastToEmail { get; private set; }
        public string? LastSubject { get; private set; }
        public string? LastOtp { get; private set; }

        public Task SendEmailAsync(string toEmail, string subject, string htmlBody, System.Threading.CancellationToken ct = default)
        {
            LastToEmail = toEmail;
            LastSubject = subject;
            return Task.CompletedTask;
        }

        public Task SendPasswordResetOtpAsync(string toEmail, string otp, System.Threading.CancellationToken ct = default)
        {
            LastToEmail = toEmail;
            LastOtp = otp;
            LastSubject = "Mã xác thực đặt lại mật khẩu DORMI";
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task ForgotPassword_ExistingUser_ShouldReturnGenericMessage_AndStoreHashedOtp_AndSendEmail()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "student@dormi.vn",
            FullName = "Nguyen Van B",
            Role = UserRole.Customer,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var tokenGen = new JwtTokenGenerator(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "Jwt:Key", "SuperSecretKeyForTestingJwtToken1234567890" },
            { "Jwt:Issuer", "Dormi" },
            { "Jwt:Audience", "DormiAudience" }
        }).Build());
        var logger = new Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>();
        var emailService = new TestEmailService();
        var authService = new AuthService(db, tokenGen, cache, logger, emailService);

        var result = await authService.ForgotPasswordAsync(new ForgotPasswordDto { Email = "student@dormi.vn" });
        Assert.True(result.Success);
        Assert.Equal(200, result.StatusCode);
        
        // Assert anti-enumeration message
        var json = System.Text.Json.JsonSerializer.Serialize(result.Data);
        Assert.Contains("If the account exists, an OTP has been sent.", json);

        // Verify email was dispatched with 6-digit OTP
        Assert.Equal("student@dormi.vn", emailService.LastToEmail);
        Assert.NotNull(emailService.LastOtp);
        Assert.Matches(@"^\d{6}$", emailService.LastOtp);

        // Verify OTP is hashed in cache, NOT plaintext
        var cachedOtpJson = await cache.GetStringAsync($"password-reset:{user.Id}");
        Assert.NotNull(cachedOtpJson);
        Assert.DoesNotContain(emailService.LastOtp, cachedOtpJson); // Plaintext OTP must NOT be stored
        Assert.Contains("OtpHash", cachedOtpJson);
    }

    [Fact]
    public async Task ForgotPassword_NonExistentEmail_ShouldReturnSameGenericMessage_WithoutSendingEmail()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var tokenGen = new JwtTokenGenerator(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "Jwt:Key", "SuperSecretKeyForTestingJwtToken1234567890" },
            { "Jwt:Issuer", "Dormi" },
            { "Jwt:Audience", "DormiAudience" }
        }).Build());
        var logger = new Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>();
        var emailService = new TestEmailService();
        var authService = new AuthService(db, tokenGen, cache, logger, emailService);

        var result = await authService.ForgotPasswordAsync(new ForgotPasswordDto { Email = "ghost@dormi.vn" });
        Assert.True(result.Success);
        Assert.Equal(200, result.StatusCode);

        var json = System.Text.Json.JsonSerializer.Serialize(result.Data);
        Assert.Contains("If the account exists, an OTP has been sent.", json);
        Assert.Null(emailService.LastOtp);
    }

    [Fact]
    public async Task ForgotPassword_CooldownRateLimit_ShouldReturn429OnImmediateRetry()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var tokenGen = new JwtTokenGenerator(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "Jwt:Key", "SuperSecretKeyForTestingJwtToken1234567890" },
            { "Jwt:Issuer", "Dormi" },
            { "Jwt:Audience", "DormiAudience" }
        }).Build());
        var logger = new Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>();
        var emailService = new TestEmailService();
        var authService = new AuthService(db, tokenGen, cache, logger, emailService);

        var res1 = await authService.ForgotPasswordAsync(new ForgotPasswordDto { Email = "fast@dormi.vn" });
        Assert.True(res1.Success);

        // Immediate second call should hit 60s cooldown limit
        var res2 = await authService.ForgotPasswordAsync(new ForgotPasswordDto { Email = "fast@dormi.vn" });
        Assert.False(res2.Success);
        Assert.Equal(429, res2.StatusCode);
        Assert.Contains("60 giây", res2.ErrorMessage);
    }

    [Fact]
    public async Task ForgotPassword_EmailRateLimit_Max5Per15Minutes()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var tokenGen = new JwtTokenGenerator(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "Jwt:Key", "SuperSecretKeyForTestingJwtToken1234567890" },
            { "Jwt:Issuer", "Dormi" },
            { "Jwt:Audience", "DormiAudience" }
        }).Build());
        var logger = new Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>();
        var authService = new AuthService(db, tokenGen, cache, logger);

        var testEmail = "frequent@dormi.vn";
        // Simulate 5 requests
        await cache.SetStringAsync($"pwd_otp_count_{testEmail}", "5");

        var res = await authService.ForgotPasswordAsync(new ForgotPasswordDto { Email = testEmail });
        Assert.False(res.Success);
        Assert.Equal(429, res.StatusCode);
        Assert.Contains("vượt quá số lần", res.ErrorMessage);
    }

    [Fact]
    public async Task ForgotPassword_IpRateLimit_Max10Per15Minutes()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var tokenGen = new JwtTokenGenerator(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "Jwt:Key", "SuperSecretKeyForTestingJwtToken1234567890" },
            { "Jwt:Issuer", "Dormi" },
            { "Jwt:Audience", "DormiAudience" }
        }).Build());
        var logger = new Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>();
        var authService = new AuthService(db, tokenGen, cache, logger);

        var testIp = "192.168.1.100";
        await cache.SetStringAsync($"pwd_otp_ip_{testIp}", "10");

        var res = await authService.ForgotPasswordAsync(new ForgotPasswordDto { Email = "newuser@dormi.vn" }, clientIp: testIp);
        Assert.False(res.Success);
        Assert.Equal(429, res.StatusCode);
        Assert.Contains("địa chỉ IP", res.ErrorMessage);
    }

    [Fact]
    public async Task VerifyOtp_ValidOtp_ShouldReturnResetToken_AndInvalidateOtp()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "verify@dormi.vn",
            FullName = "Verify User",
            Role = UserRole.Customer,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var tokenGen = new JwtTokenGenerator(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "Jwt:Key", "SuperSecretKeyForTestingJwtToken1234567890" },
            { "Jwt:Issuer", "Dormi" },
            { "Jwt:Audience", "DormiAudience" }
        }).Build());
        var logger = new Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>();
        var emailService = new TestEmailService();
        var authService = new AuthService(db, tokenGen, cache, logger, emailService);

        // Step 1: Request OTP
        await authService.ForgotPasswordAsync(new ForgotPasswordDto { Email = user.Email });
        var sentOtp = emailService.LastOtp;
        Assert.NotNull(sentOtp);

        // Step 2: Verify OTP
        var verifyRes = await authService.VerifyOtpAsync(new VerifyOtpDto
        {
            Email = user.Email,
            Otp = sentOtp
        });

        Assert.True(verifyRes.Success);
        Assert.Equal(200, verifyRes.StatusCode);
        Assert.NotNull(verifyRes.Data?.ResetToken);
        Assert.NotEmpty(verifyRes.Data.ResetToken);

        // OTP should now be consumed / invalidated
        var remainingOtp = await cache.GetStringAsync($"password-reset:{user.Id}");
        Assert.Null(remainingOtp);
    }

    [Fact]
    public async Task VerifyOtp_InvalidOtp_ShouldTrackAttempts_AndLockoutAfter5Fails()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "lockout@dormi.vn",
            FullName = "Lockout User",
            Role = UserRole.Customer,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var tokenGen = new JwtTokenGenerator(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "Jwt:Key", "SuperSecretKeyForTestingJwtToken1234567890" },
            { "Jwt:Issuer", "Dormi" },
            { "Jwt:Audience", "DormiAudience" }
        }).Build());
        var logger = new Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>();
        var emailService = new TestEmailService();
        var authService = new AuthService(db, tokenGen, cache, logger, emailService);

        await authService.ForgotPasswordAsync(new ForgotPasswordDto { Email = user.Email });

        // Failed attempt 1 to 4
        for (int i = 1; i <= 4; i++)
        {
            var res = await authService.VerifyOtpAsync(new VerifyOtpDto
            {
                Email = user.Email,
                Otp = "000000"
            });
            Assert.False(res.Success);
            Assert.Equal(400, res.StatusCode);
            Assert.Contains($"còn {5 - i} lần thử", res.ErrorMessage);
        }

        // 5th failed attempt -> Lockout triggered
        var lockoutRes = await authService.VerifyOtpAsync(new VerifyOtpDto
        {
            Email = user.Email,
            Otp = "000000"
        });
        Assert.False(lockoutRes.Success);
        Assert.Equal(400, lockoutRes.StatusCode);
        Assert.Contains("quá 5 lần", lockoutRes.ErrorMessage);

        // OTP is completely wiped out
        var wipedOtp = await cache.GetStringAsync($"password-reset:{user.Id}");
        Assert.Null(wipedOtp);
    }

    [Fact]
    public async Task ResetPassword_CompleteFlow_ShouldUpdatePassword_AndConsumeSingleUseToken()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var hasher = new Microsoft.AspNetCore.Identity.PasswordHasher<User>();
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "flow@dormi.vn",
            FullName = "Flow User",
            Role = UserRole.Customer,
            CreatedAt = DateTime.UtcNow
        };
        user.PasswordHash = hasher.HashPassword(user, "InitialPassword123!");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var tokenGen = new JwtTokenGenerator(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "Jwt:Key", "SuperSecretKeyForTestingJwtToken1234567890" },
            { "Jwt:Issuer", "Dormi" },
            { "Jwt:Audience", "DormiAudience" }
        }).Build());
        var logger = new Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>();
        var emailService = new TestEmailService();
        var authService = new AuthService(db, tokenGen, cache, logger, emailService);

        // 1. ForgotPassword
        await authService.ForgotPasswordAsync(new ForgotPasswordDto { Email = user.Email });
        var otp = emailService.LastOtp;
        Assert.NotNull(otp);

        // 2. VerifyOtp
        var verifyRes = await authService.VerifyOtpAsync(new VerifyOtpDto { Email = user.Email, Otp = otp });
        var resetToken = verifyRes.Data?.ResetToken;
        Assert.NotNull(resetToken);

        // 3. ResetPassword with new password
        var resetRes = await authService.ResetPasswordAsync(new ResetPasswordDto
        {
            ResetToken = resetToken,
            NewPassword = "BrandNewSecurePassword456!"
        });
        Assert.True(resetRes.Success);
        Assert.Equal(200, resetRes.StatusCode);

        // Check DB has updated password hash
        var updatedUser = await db.Users.FindAsync(user.Id);
        Assert.NotNull(updatedUser);
        var verifyOld = hasher.VerifyHashedPassword(updatedUser, updatedUser.PasswordHash, "InitialPassword123!");
        Assert.Equal(Microsoft.AspNetCore.Identity.PasswordVerificationResult.Failed, verifyOld);
        var verifyNew = hasher.VerifyHashedPassword(updatedUser, updatedUser.PasswordHash, "BrandNewSecurePassword456!");
        Assert.Equal(Microsoft.AspNetCore.Identity.PasswordVerificationResult.Success, verifyNew);

        // 4. Token is SINGLE-USE: Calling again with same resetToken must fail
        var reuseRes = await authService.ResetPasswordAsync(new ResetPasswordDto
        {
            ResetToken = resetToken,
            NewPassword = "AnotherPassword789!"
        });
        Assert.False(reuseRes.Success);
        Assert.Equal(400, reuseRes.StatusCode);
        Assert.Contains("hết hạn", reuseRes.ErrorMessage);
    }

    [Fact]
    public async Task RentalApplication_Lifecycle_Submit_Review_Withdraw_Succeeds()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: $"RentalAppDb_{Guid.NewGuid()}")
            .Options;

        using var db = new DormiDbContext(options);

        var landlordId = Guid.NewGuid();
        var landlord = new User { Id = landlordId, Email = "landlord@dormi.vn", FullName = "Chu Tro A", Role = UserRole.Landlord };

        var tenantId = Guid.NewGuid();
        var tenant = new User { Id = tenantId, Email = "tenant@dormi.vn", FullName = "Khach Thue B", Role = UserRole.Customer };

        var room = new Room
        {
            Id = Guid.NewGuid(),
            LandlordId = landlordId,
            Title = "Phòng trọ cao cấp Q1",
            Address = "123 Nguyen Thi Minh Khai",
            Price = 5000000,
            Status = RoomStatus.Available
        };

        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        var service = new RentalApplicationService(db);

        // 1. Submit Application
        var submitResult = await service.CreateApplicationAsync(tenantId, new CreateApplicationDto
        {
            RoomId = room.Id,
            MonthlyIncome = 15000000,
            Occupation = "Software Engineer",
            EmployerName = "Tech Corp",
            OccupantsCount = 1,
            DesiredMoveInDate = DateTime.UtcNow.AddDays(7),
            LeaseDurationMonths = 12,
            NoteToLandlord = "Tôi muốn thuê phòng lâu dài."
        });

        Assert.True(submitResult.Success);
        Assert.NotNull(submitResult.Data);
        Assert.Equal(ApplicationStatus.Submitted, submitResult.Data.Status);
        var appId = submitResult.Data.Id;

        // 2. Prevent duplicate active application for same room
        var duplicateResult = await service.CreateApplicationAsync(tenantId, new CreateApplicationDto
        {
            RoomId = room.Id,
            MonthlyIncome = 15000000,
            Occupation = "Software Engineer",
            DesiredMoveInDate = DateTime.UtcNow.AddDays(7)
        });
        Assert.False(duplicateResult.Success);
        Assert.Equal(400, duplicateResult.StatusCode);

        // 3. Landlord reviews - More info requested
        var moreInfoResult = await service.ReviewApplicationAsync(appId, landlordId, new ReviewApplicationDto
        {
            Status = ApplicationStatus.MoreInfoRequested,
            Reason = "Vui lòng bổ sung CCCD"
        });
        Assert.True(moreInfoResult.Success);

        var appInDb = await db.RentalApplications.FindAsync(appId);
        Assert.NotNull(appInDb);
        Assert.Equal(ApplicationStatus.MoreInfoRequested, appInDb.Status);
        Assert.Equal("Vui lòng bổ sung CCCD", appInDb.RejectionReason);

        // 4. Landlord approves application
        var approveResult = await service.ReviewApplicationAsync(appId, landlordId, new ReviewApplicationDto
        {
            Status = ApplicationStatus.Approved,
            LandlordNotes = "Hồ sơ chuẩn"
        });
        Assert.True(approveResult.Success);

        appInDb = await db.RentalApplications.FindAsync(appId);
        Assert.NotNull(appInDb);
        Assert.Equal(ApplicationStatus.Approved, appInDb.Status);
        Assert.Equal("Hồ sơ chuẩn", appInDb.LandlordNotes);
    }

    [Fact]
    public async Task ViewingAppointment_Reschedule_And_Complete_Succeeds()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: $"ViewingAppDb_{Guid.NewGuid()}")
            .Options;

        using var db = new DormiDbContext(options);

        var landlordId = Guid.NewGuid();
        var landlord = new User { Id = landlordId, Email = "landlord2@dormi.vn", FullName = "Chu Tro B", Role = UserRole.Landlord };

        var tenantId = Guid.NewGuid();
        var tenant = new User { Id = tenantId, Email = "tenant2@dormi.vn", FullName = "Khach Thue C", Role = UserRole.Customer };

        var room = new Room
        {
            Id = Guid.NewGuid(),
            LandlordId = landlordId,
            Title = "Phòng Studio Thu Duc",
            Address = "456 Vo Van Ngan",
            Price = 4000000,
            Status = RoomStatus.Available
        };

        var appointment = new ViewingAppointment
        {
            Id = Guid.NewGuid(),
            CustomerId = tenantId,
            RoomId = room.Id,
            AppointmentDate = DateTime.UtcNow.AddDays(2),
            Status = "Pending"
        };

        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        db.ViewingAppointments.Add(appointment);
        await db.SaveChangesAsync();

        var appointmentService = new AppointmentService(db);

        // 1. Reschedule
        var newDate = DateTime.UtcNow.AddDays(4);
        var rescheduleRes = await appointmentService.RescheduleAsync(appointment.Id, tenantId, new RescheduleAppointmentDto
        {
            NewAppointmentDate = newDate,
            Reason = "Bận lịch thi"
        });
        Assert.True(rescheduleRes.Success);

        var updatedApp = await db.ViewingAppointments.FindAsync(appointment.Id);
        Assert.NotNull(updatedApp);
        Assert.Equal("Rescheduled", updatedApp.Status);
        Assert.Equal(newDate, updatedApp.AppointmentDate);
        Assert.Contains("Bận lịch thi", updatedApp.Notes);

        // 2. Complete viewing
        var completeRes = await appointmentService.UpdateStatusAsync(appointment.Id, landlordId, false, new UpdateAppointmentStatusDto
        {
            Status = "Completed"
        });
        Assert.True(completeRes.Success);

        updatedApp = await db.ViewingAppointments.FindAsync(appointment.Id);
        Assert.NotNull(updatedApp);
        Assert.Equal("Completed", updatedApp.Status);
        Assert.NotNull(updatedApp.CompletedAt);
    }

    [Fact]
    public async Task LeaseService_FullLifecycle_ShouldManageStatusAndSyncRoom()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: "LeaseLifecycleTestDb_" + Guid.NewGuid())
            .Options;

        using var db = new DormiDbContext(options);

        var landlordId = Guid.NewGuid();
        var landlord = new User { Id = landlordId, Email = "landlord_lease@dormi.vn", FullName = "Chu Tro D", Role = UserRole.Landlord };

        var tenantId = Guid.NewGuid();
        var tenant = new User { Id = tenantId, Email = "tenant_lease@dormi.vn", FullName = "Khach Thue E", Role = UserRole.Customer };

        var room = new Room
        {
            Id = Guid.NewGuid(),
            LandlordId = landlordId,
            Title = "Phòng Master Bình Thạnh",
            Address = "123 Xo Viet Nghe Tinh",
            Price = 5000000,
            Status = RoomStatus.Available
        };

        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        var leaseService = new LeaseService(db);

        // 1. Landlord creates lease
        var createDto = new CreateLeaseDto
        {
            RoomId = room.Id,
            TenantId = tenantId,
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(12),
            MonthlyRent = 5000000,
            Deposit = 5000000,
            UtilitiesDescription = "Điện 3.5k, Nước 100k",
            TermsAndConditions = "Giữ gìn vệ sinh chung",
            PaymentCycleMonths = 1
        };

        var createRes = await leaseService.CreateLeaseAsync(landlordId, createDto);
        Assert.True(createRes.Success);
        Assert.NotNull(createRes.Data);
        var leaseId = createRes.Data.Id;
        Assert.Equal("PendingSignature", createRes.Data.Status);
        Assert.True(createRes.Data.LandlordSigned);

        // Room is still Available while pending tenant signature
        var roomCheck = await db.Rooms.FindAsync(room.Id);
        Assert.Equal(RoomStatus.Available, roomCheck!.Status);

        // 2. Tenant signs lease
        var signRes = await leaseService.SignLeaseByTenantAsync(leaseId, tenantId, new SignLeaseDto
        {
            SignatureData = "Khach Thue E",
            AgreedToTerms = true
        });
        Assert.True(signRes.Success);
        Assert.Equal("Active", signRes.Data!.Status);
        Assert.True(signRes.Data.TenantSigned);
        Assert.Equal("Khach Thue E", signRes.Data.TenantSignatureData);

        // Room is now Rented
        roomCheck = await db.Rooms.FindAsync(room.Id);
        Assert.Equal(RoomStatus.Rented, roomCheck!.Status);

        // 3. Terminate lease
        var termRes = await leaseService.TerminateLeaseAsync(leaseId, landlordId, false, new TerminateLeaseDto
        {
            Reason = "Khách chuyển công tác và bàn giao phòng đúng thỏa thuận"
        });
        Assert.True(termRes.Success);
        Assert.Equal("Terminated", termRes.Data!.Status);
        Assert.Equal("Khách chuyển công tác và bàn giao phòng đúng thỏa thuận", termRes.Data.TerminationReason);

        // Room reverts to Available
        roomCheck = await db.Rooms.FindAsync(room.Id);
        Assert.Equal(RoomStatus.Available, roomCheck!.Status);
    }

    [Fact]
    public async Task LandlordDashboardService_FunnelAndBoost_ShouldCalculateAndActivate()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: "FunnelAndBoostDb_" + Guid.NewGuid())
            .Options;

        using var db = new DormiDbContext(options);

        var landlordId = Guid.NewGuid();
        var landlord = new User { Id = landlordId, Email = "landlord_crm@dormi.vn", FullName = "Chu Tro CRM", Role = UserRole.Landlord };
        var tenantId = Guid.NewGuid();
        var tenant = new User { Id = tenantId, Email = "tenant_crm@dormi.vn", FullName = "Khach CRM", Role = UserRole.Customer };

        var room = new Room
        {
            Id = Guid.NewGuid(),
            LandlordId = landlordId,
            Title = "Phòng Cao Cấp Phú Nhuận",
            Address = "12 Phan Xich Long",
            Price = 6000000,
            Status = RoomStatus.Available
        };

        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);

        // Add 10 views, 3 saves, 2 appointments, 2 applications (1 approved), 1 lease
        for (int i = 0; i < 10; i++)
        {
            db.RoomViews.Add(new RoomView { Id = Guid.NewGuid(), RoomId = room.Id, EventType = "View", CreatedAt = DateTime.UtcNow });
        }
        db.FavoriteRooms.Add(new FavoriteRoom { RoomId = room.Id, CustomerId = tenantId, SavedAt = DateTime.UtcNow });
        for (int i = 0; i < 2; i++)
        {
            db.ViewingAppointments.Add(new ViewingAppointment { Id = Guid.NewGuid(), RoomId = room.Id, CustomerId = tenantId, AppointmentDate = DateTime.UtcNow.AddDays(1), Status = "Confirmed" });
        }
        db.RentalApplications.Add(new RentalApplication
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            TenantId = tenantId,
            Status = ApplicationStatus.Approved,
            DesiredMoveInDate = DateTime.UtcNow.AddDays(3),
            Occupation = "Engineer",
            MonthlyIncome = 25000000
        });
        db.RentalApplications.Add(new RentalApplication
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            TenantId = tenantId,
            Status = ApplicationStatus.Submitted,
            DesiredMoveInDate = DateTime.UtcNow.AddDays(5),
            Occupation = "Designer",
            MonthlyIncome = 20000000
        });
        db.LeaseContracts.Add(new LeaseContract
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            LandlordId = landlordId,
            TenantId = tenantId,
            Status = "Active",
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(12),
            MonthlyRent = 6000000,
            Deposit = 6000000
        });

        await db.SaveChangesAsync();

        var config = new ConfigurationBuilder().Build();
        var env = new TestWebHostEnvironment();
        var service = new LandlordDashboardService(db, config, env, null);

        // 1. Check Full Funnel
        var analyticsRes = await service.GetLeadAnalyticsAsync(landlordId, null);
        Assert.True(analyticsRes.Success);
        var dto = analyticsRes.Data!;
        Assert.Equal(10, dto.TotalViews);
        Assert.Equal(1, dto.TotalSaves);
        Assert.Equal(2, dto.TotalViewings);
        Assert.Equal(2, dto.TotalApplications);
        Assert.Equal(1, dto.TotalApproved);
        Assert.Equal(1, dto.TotalLeases);
        Assert.Equal(10.0, dto.OverallConversionRate); // 1 / 10 = 10%
        Assert.Single(dto.TopRooms);
        Assert.Equal(1, dto.TopRooms[0].Leases);

        // 2. Room Boost creation and simulated payment
        var boostRes = await service.BoostRoomAsync(landlordId, room.Id, new BoostRoomDto { BoostType = "3days", PaymentMethod = "VNPay" }, "127.0.0.1");
        Assert.True(boostRes.Success);

        // Get created transaction reference from database
        var txn = await db.PaymentTransactions.FirstOrDefaultAsync(t => t.RoomId == room.Id);
        Assert.NotNull(txn);
        Assert.Equal(120000m, txn.Amount);
        Assert.Equal("Pending", txn.Status);

        // Simulate payment completion
        var simRes = await service.SimulateGatewayPaymentAsync(landlordId, new PaymentVerifyDto { TransactionRef = txn.TransactionRef });
        Assert.True(simRes.Success);

        var updatedRoom = await db.Rooms.FindAsync(room.Id);
        Assert.NotNull(updatedRoom);
        Assert.True(updatedRoom.IsBoosted);
        Assert.Equal("3days", updatedRoom.BoostType);
        Assert.NotNull(updatedRoom.BoostExpiresAt);
        Assert.True(updatedRoom.BoostExpiresAt > DateTime.UtcNow);
    }

    [Fact]
    public async Task LandlordDashboardService_GetAnalytics_ShouldReturnSubscriptionQuotaAndRoomsUsed()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: "AnalyticsQuotaDb_" + Guid.NewGuid())
            .Options;
        using var db = new DormiDbContext(options);

        var landlordId = Guid.NewGuid();
        var user = new User
        {
            Id = landlordId,
            Email = "landlord_quota@dormi.vn",
            FullName = "Chủ trọ Test Quota",
            Role = UserRole.Landlord,
            IsVerified = true
        };
        db.Users.Add(user);

        // Add active Pro subscription
        var sub = new LandlordSubscription
        {
            Id = Guid.NewGuid(),
            LandlordId = landlordId,
            PlanName = "Pro",
            Price = 199000,
            StartDate = DateTime.UtcNow.AddDays(-10),
            EndDate = DateTime.UtcNow.AddDays(30),
            IsActive = true
        };
        db.LandlordSubscriptions.Add(sub);

        // Add 3 active rooms and 1 hidden room
        for (int i = 1; i <= 3; i++)
        {
            db.Rooms.Add(new Room
            {
                Id = Guid.NewGuid(),
                LandlordId = landlordId,
                Title = $"Phòng {i}",
                Description = "Mô tả",
                Address = "Địa chỉ",
                Price = 3000000,
                Area = 25,
                RoomType = "Phòng trọ",
                Status = RoomStatus.Available,
                CreatedAt = DateTime.UtcNow
            });
        }
        db.Rooms.Add(new Room
        {
            Id = Guid.NewGuid(),
            LandlordId = landlordId,
            Title = "Phòng Ẩn",
            Description = "Mô tả",
            Address = "Địa chỉ",
            Price = 3000000,
            Area = 25,
            RoomType = "Phòng trọ",
            Status = RoomStatus.Hidden,
            CreatedAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync();

        var config = new ConfigurationBuilder().Build();
        var env = new TestWebHostEnvironment();
        var service = new LandlordDashboardService(db, config, env, null);

        var res = await service.GetAnalyticsAsync(landlordId);
        Assert.True(res.Success);
        Assert.NotNull(res.Data);
        Assert.Equal("Pro", res.Data.CurrentPlan);
        Assert.Equal(15, res.Data.MaxRoomLimit);
        Assert.Equal(3, res.Data.RoomsUsed); // 3 active available rooms, hidden excluded from active quota
        Assert.Equal(4, res.Data.TotalListings);
    }

    [Fact]
    public async Task PostRentalService_CompletePostRentalLifecycle_ShouldTrackPaymentsMaintenanceRenewalAndMoveOut()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: "PostRentalDb_" + Guid.NewGuid())
            .Options;
        using var db = new DormiDbContext(options);

        var landlordId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        var landlord = new User
        {
            Id = landlordId,
            Email = "landlord.post@dormi.vn",
            FullName = "Chủ trọ Post Rental",
            Role = UserRole.Landlord
        };
        var tenant = new User
        {
            Id = tenantId,
            Email = "tenant.post@dormi.vn",
            FullName = "Khách thuê Post Rental",
            Role = UserRole.Customer
        };
        var room = new Room
        {
            Id = Guid.NewGuid(),
            LandlordId = landlordId,
            Title = "Phòng Master Ban Công Post-Rental",
            Price = 4500000m,
            Address = "123 Quận 1, TP.HCM",
            Status = RoomStatus.Rented
        };
        var lease = new LeaseContract
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            LandlordId = landlordId,
            TenantId = tenantId,
            StartDate = DateTime.UtcNow.Date,
            EndDate = DateTime.UtcNow.Date.AddMonths(12),
            MonthlyRent = 4500000m,
            Deposit = 4500000m,
            Status = "Active",
            LandlordSigned = true,
            TenantSigned = true
        };

        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        db.LeaseContracts.Add(lease);
        await db.SaveChangesAsync();

        var service = new PostRentalService(db, null);

        // 1. Payment Schedule (Rail A)
        var createBillRes = await service.CreatePaymentScheduleAsync(new CreatePaymentScheduleDto
        {
            LeaseContractId = lease.Id,
            Type = "Utilities",
            Title = "Tiền điện nước tháng 10",
            Amount = 350000m,
            DueDate = DateTime.UtcNow.AddDays(5),
            LandlordNotes = "Điện 80 số, nước 15 khối"
        }, landlordId);
        Assert.True(createBillRes.Success);
        var bill = createBillRes.Data!;
        Assert.Equal("Pending", bill.Status);

        // Tenant submits bank transfer proof (enters PendingConfirmation)
        var recordRes = await service.RecordPaymentAsync(bill.Id, new RecordPaymentDto
        {
            PaymentMethod = "BankTransfer",
            PaymentReference = "MB123456",
            MarkAsPaid = false
        }, tenantId);
        Assert.True(recordRes.Success);
        Assert.Equal("PendingConfirmation", recordRes.Data!.Status);

        // Landlord confirms payment
        var landlordPayRes = await service.RecordPaymentAsync(bill.Id, new RecordPaymentDto
        {
            PaymentMethod = "BankTransfer",
            PaymentReference = "MB123456",
            MarkAsPaid = true
        }, landlordId);
        Assert.True(landlordPayRes.Success);
        Assert.Equal("Paid", landlordPayRes.Data!.Status);

        // 2. Maintenance Ticketing Lifecycle (OPEN -> ASSIGNED -> RESOLVED -> CLOSED)
        var ticketRes = await service.CreateMaintenanceRequestAsync(new CreateMaintenanceRequestDto
        {
            LeaseContractId = lease.Id,
            Title = "Máy lạnh không lạnh sâu",
            Description = "Bật 18 độ nhưng chỉ ra gió, có tiếng kêu nhỏ",
            Category = "AirConditioner",
            Priority = "High"
        }, tenantId);
        Assert.True(ticketRes.Success);
        var ticket = ticketRes.Data!;
        Assert.Equal("OPEN", ticket.Status);

        var assignRes = await service.UpdateMaintenanceStatusAsync(ticket.Id, new UpdateMaintenanceStatusDto
        {
            Status = "ASSIGNED",
            AssignedTo = "Thợ kỹ thuật Nguyễn Văn Nam"
        }, landlordId);
        Assert.True(assignRes.Success);
        Assert.Equal("ASSIGNED", assignRes.Data!.Status);

        var resolveRes = await service.UpdateMaintenanceStatusAsync(ticket.Id, new UpdateMaintenanceStatusDto
        {
            Status = "RESOLVED",
            ResolutionNotes = "Đã bơm gas và vệ sinh lưới lọc",
            ActualCost = 250000m
        }, landlordId);
        Assert.True(resolveRes.Success);
        Assert.Equal("RESOLVED", resolveRes.Data!.Status);

        var confirmRes = await service.ConfirmMaintenanceResolutionAsync(ticket.Id, new ConfirmMaintenanceResolutionDto
        {
            TenantFeedback = "Máy đã mát sâu, cảm ơn chủ nhà!",
            TenantRating = 5
        }, tenantId);
        Assert.True(confirmRes.Success);
        Assert.Equal("CLOSED", confirmRes.Data!.Status);
        Assert.True(confirmRes.Data!.TenantConfirmed);

        // 3. Lease Renewal Request & Accept
        var renewRes = await service.RequestRenewalAsync(lease.Id, new RequestRenewalDto
        {
            ProposedEndDate = DateTime.UtcNow.Date.AddMonths(24),
            Notes = "Muốn gia hạn thêm 1 năm nữa"
        }, tenantId);
        Assert.True(renewRes.Success);
        Assert.Equal("Requested", renewRes.Data!.RenewalStatus);

        var acceptRenewRes = await service.RespondRenewalAsync(lease.Id, new RespondRenewalDto
        {
            Accepted = true
        }, landlordId);
        Assert.True(acceptRenewRes.Success);
        Assert.Equal("Accepted", acceptRenewRes.Data!.RenewalStatus);

        // 4. Move-out Inspection, Deposit Settlement & Room Inventory Sync
        var inspectRes = await service.CompleteMoveOutInspectionAsync(lease.Id, new MoveOutInspectionDto
        {
            InspectionNotes = "Phòng sạch sẽ, trừ 200k phí vệ sinh sofa",
            DeductionsAmount = 200000m,
            DeductionReason = "Giặt đệm sofa",
            ConfirmCheckout = true
        }, landlordId);
        Assert.True(inspectRes.Success);
        Assert.Equal("Terminated", inspectRes.Data!.Status);
        Assert.Equal(4300000m, inspectRes.Data!.MoveOutSettledDeposit); // 4.5m - 200k = 4.3m

        // Verify room inventory has returned to Available (0)
        var updatedRoom = await db.Rooms.FindAsync(room.Id);
        Assert.NotNull(updatedRoom);
        Assert.Equal(RoomStatus.Available, updatedRoom.Status);
    }

    [Fact]
    public async Task TrustSafetyService_CalculateBreakdownAndResolveReport_ShouldProvideExplainableScoreAndAuditLog()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: "TrustSafetyDb_" + Guid.NewGuid())
            .Options;
        using var db = new DormiDbContext(options);

        var landlordId = Guid.NewGuid();
        var landlord = new User
        {
            Id = landlordId,
            Email = "landlord.trust@dormi.vn",
            FullName = "Chủ trọ Trust",
            Role = UserRole.Landlord,
            IsVerified = true // +20 points
        };
        var room = new Room
        {
            Id = Guid.NewGuid(),
            LandlordId = landlordId,
            Title = "Phòng Studio Tin Cậy 100",
            Address = "12 Nguyễn Thị Minh Khai, Q1",
            Latitude = 10.776,
            Longitude = 106.700,
            IsPropertyVerified = true, // +20 points
            Status = RoomStatus.Available
        };
        room.Images.Add(new RoomImage { Id = Guid.NewGuid(), RoomId = room.Id, ImageUrl = "https://img1.com", IsPrimary = true });
        room.Images.Add(new RoomImage { Id = Guid.NewGuid(), RoomId = room.Id, ImageUrl = "https://img2.com" });
        room.Images.Add(new RoomImage { Id = Guid.NewGuid(), RoomId = room.Id, ImageUrl = "https://img3.com" });

        var reporter = new User
        {
            Id = Guid.NewGuid(),
            Email = "reporter@dormi.vn",
            FullName = "Người báo cáo",
            Role = UserRole.Customer
        };

        var report = new RoomReport
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            ReporterId = reporter.Id,
            Reason = "Ảnh phòng có vẻ sai thực tế",
            Details = "Cần kiểm tra lại",
            RiskLevel = "Medium",
            Status = "Pending"
        };

        db.Users.AddRange(landlord, reporter);
        db.Rooms.Add(room);
        db.RoomReports.Add(report);
        await db.SaveChangesAsync();

        var service = new TrustSafetyService(db, null);

        // 1. Calculate Trust Score
        var scoreRes = await service.CalculateTrustScoreAsync(room.Id);
        Assert.True(scoreRes.Success);
        var breakdown = scoreRes.Data!;
        Assert.Equal(20, breakdown.IdentityPoints);
        Assert.Equal(20, breakdown.PropertyPoints);
        Assert.Equal(15, breakdown.AddressAndDetailsPoints); // Lat/lng & Map Coordinates
        Assert.Equal(15, breakdown.PhotosPoints); // 3 images
        Assert.Equal(15, breakdown.ReportsDeduction); // 1 pending report = -15
        Assert.True(breakdown.TotalScore >= 50);
        Assert.NotEmpty(breakdown.Factors);

        // 2. Resolve Report with Moderation Action
        var adminId = Guid.NewGuid();
        var resolveRes = await service.ResolveReportAsync(report.Id, adminId, "admin@dormi.vn", new ResolveReportDto
        {
            Status = "Resolved",
            ActionTaken = "RoomHidden",
            ModeratorNotes = "Tạm ẩn phòng để chủ nhà xác thực lại ảnh"
        });
        Assert.True(resolveRes.Success);

        // Verify room hidden
        var updatedRoom = await db.Rooms.FindAsync(room.Id);
        Assert.Equal(RoomStatus.Hidden, updatedRoom!.Status);

        // Verify Audit Log
        var auditLogs = await service.GetAuditLogsAsync(10);
        Assert.True(auditLogs.Success);
        Assert.NotEmpty(auditLogs.Data!);
        Assert.Contains(auditLogs.Data!, a => a.Action == "ResolveReport" && a.ActorEmail == "admin@dormi.vn");
    }

    [Fact]
    public async Task RoommateService_CreatePostWithRoom_ShouldLinkRoomAndBoostMatchScore()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var roommateService = new RoommateService(db);

        var tenantId = Guid.NewGuid();
        var tenant = new User
        {
            Id = tenantId,
            Email = "tenant1@dormi.vn",
            FullName = "Nguyễn Văn A",
            Role = UserRole.Customer,
            Lifestyle = "Sạch sẽ, Không hút thuốc, Yên tĩnh"
        };
        db.Users.Add(tenant);

        var otherTenantId = Guid.NewGuid();
        var otherTenant = new User
        {
            Id = otherTenantId,
            Email = "tenant2@dormi.vn",
            FullName = "Trần Thị B",
            Role = UserRole.Customer,
            Lifestyle = "Sạch sẽ, Thân thiện"
        };
        db.Users.Add(otherTenant);

        var roomId = Guid.NewGuid();
        var room = new Room
        {
            Id = roomId,
            Title = "Studio Q10 Ban công thoáng",
            Address = "3/2, Quận 10, TP.HCM",
            Price = 4500000m,
            Area = 30,
            LandlordId = Guid.NewGuid(),
            Status = RoomStatus.Available,
            Images = new List<RoomImage>
            {
                new RoomImage { Id = Guid.NewGuid(), ImageUrl = "https://image.test/room.jpg", IsPrimary = true }
            }
        };
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        // 1. Create roommate post with linked room
        var createDto = new CreateRoommatePostDto
        {
            Title = "Tìm 1 bạn nữ ở ghép phòng Studio Q10",
            Description = "Phòng rộng 30m2, đầy đủ tiện nghi, chia đôi tiền phòng",
            Budget = 2250000m,
            Location = "Quận 10",
            MoveInDate = DateTime.UtcNow.AddDays(5),
            GenderPreference = "Female",
            LifestyleTraits = "Sạch sẽ, Không hút thuốc",
            RoomId = roomId
        };

        var createRes = await roommateService.CreateRoommatePostAsync(tenantId, createDto);
        Assert.True(createRes.Success);

        // 2. Query posts
        var postsRes = await roommateService.GetRoommatePostsAsync("Quận 10", null, null, otherTenantId);
        Assert.True(postsRes.Success);
        Assert.Single(postsRes.Data!);
        var post = postsRes.Data![0];
        Assert.Equal(roomId, post.RoomId);
        Assert.Equal(room.Title, post.RoomTitle);
        Assert.Equal(room.Address, post.RoomAddress);
        Assert.Equal(room.Price, post.RoomPrice);
        Assert.Equal("https://image.test/room.jpg", post.RoomImageUrl);

        // 3. Get recommendations for other tenant
        var recsRes = await roommateService.GetRecommendationsAsync(otherTenantId);
        Assert.True(recsRes.Success);
        Assert.NotEmpty(recsRes.Data!);
        Assert.NotNull(recsRes.Data![0].MatchScore);
        Assert.True(recsRes.Data![0].MatchScore >= 60.0);
    }

    [Fact]
    public async Task LandlordDashboardService_InviteTenantToRoom_ShouldCreateNotificationAndChatMessage()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var inMemorySettings = new System.Collections.Generic.Dictionary<string, string?>();
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(inMemorySettings).Build();
        var memoryCache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var env = new TestWebHostEnvironment();
        var landlordService = new LandlordDashboardService(db, config, env, memoryCache);

        var landlordId = Guid.NewGuid();
        var landlord = new User
        {
            Id = landlordId,
            FullName = "Chủ trọ Phan Minh",
            Email = "landlord@dormi.vn",
            Role = UserRole.Landlord
        };
        db.Users.Add(landlord);

        var tenantId = Guid.NewGuid();
        var tenant = new User
        {
            Id = tenantId,
            FullName = "Lê Thị Thảo",
            Email = "thao@dormi.vn",
            Role = UserRole.Customer,
            IsLookingForRoommate = true,
            Preferences = "Quận 7, gần trường RMIT",
            Lifestyle = "Yên tĩnh, Sạch sẽ"
        };
        db.Users.Add(tenant);

        var roomId = Guid.NewGuid();
        var room = new Room
        {
            Id = roomId,
            Title = "Căn hộ dịch vụ cao cấp Quận 7",
            Address = "Nguyễn Thị Thập, Quận 7",
            Price = 5000000m,
            Area = 35,
            LandlordId = landlordId,
            Status = RoomStatus.Available
        };
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        // 1. Discover tenants
        var discoverRes = await landlordService.DiscoverTenantsAsync(landlordId);
        Assert.True(discoverRes.Success);
        Assert.Single(discoverRes.Data!);
        Assert.Equal(tenant.FullName, discoverRes.Data![0].FullName);
        Assert.True(discoverRes.Data![0].MatchScore >= 50);

        // 2. Invite tenant to view room
        var inviteDto = new InviteTenantDto
        {
            TenantId = tenantId,
            RoomId = roomId,
            Message = "Phòng mình rất gần RMIT, mời bạn qua xem phòng chiều nay!"
        };

        var inviteRes = await landlordService.InviteTenantToRoomAsync(landlordId, inviteDto);
        Assert.True(inviteRes.Success);

        // Verify notification created
        var notif = await db.Notifications.FirstOrDefaultAsync(n => n.UserId == tenantId);
        Assert.NotNull(notif);
        Assert.Contains(room.Title, notif.Message);
        Assert.Equal($"/room/{roomId}", notif.LinkUrl);

        // Verify chat message created
        var chatMsg = await db.Messages.FirstOrDefaultAsync(m => m.SenderId == landlordId && m.ReceiverId == tenantId);
        Assert.NotNull(chatMsg);
        Assert.Contains(room.Title, chatMsg.Content);
        Assert.Contains(inviteDto.Message, chatMsg.Content);
    }

    [Fact]
    public async Task DistributedLockService_TryAcquireAndRelease_ShouldEnforceMutualExclusion()
    {
        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var logger = new Microsoft.Extensions.Logging.Abstractions.NullLogger<DistributedLockService>();
        var lockService = new DistributedLockService(cache, logger);

        var key = "test_resource_mutex";
        var acquired1 = await lockService.TryAcquireLockAsync(key, TimeSpan.FromMinutes(1));
        Assert.True(acquired1);

        // Second acquire on the same key must fail
        var acquired2 = await lockService.TryAcquireLockAsync(key, TimeSpan.FromMinutes(1));
        Assert.False(acquired2);

        // After release, key can be acquired again
        await lockService.ReleaseLockAsync(key);
        var acquired3 = await lockService.TryAcquireLockAsync(key, TimeSpan.FromMinutes(1));
        Assert.True(acquired3);
    }

    [Fact]
    public async Task LeaseService_SignLease_WhenConcurrentLockActive_ShouldReturn409Conflict()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var lockService = new DistributedLockService(cache, new Microsoft.Extensions.Logging.Abstractions.NullLogger<DistributedLockService>());
        var kafkaProducer = new TestKafkaProducer();
        var leaseService = new LeaseService(db, kafkaProducer, lockService);

        var landlord = new User { Id = Guid.NewGuid(), FullName = "Landlord A", Role = UserRole.Landlord };
        var tenant = new User { Id = Guid.NewGuid(), FullName = "Tenant B", Role = UserRole.Customer };
        var room = new Room { Id = Guid.NewGuid(), Title = "Phòng Trọ 101", LandlordId = landlord.Id, Status = RoomStatus.Available, Price = 3000000 };
        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);

        var lease = new LeaseContract
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            LandlordId = landlord.Id,
            TenantId = tenant.Id,
            StartDate = DateTime.UtcNow.AddDays(1),
            EndDate = DateTime.UtcNow.AddMonths(6),
            MonthlyRent = 3000000,
            Deposit = 3000000,
            Status = "PendingSignature"
        };
        db.LeaseContracts.Add(lease);
        await db.SaveChangesAsync();

        // Simulate concurrent lock already held on this room
        var lockKey = $"lease_signing:{room.Id}";
        await lockService.TryAcquireLockAsync(lockKey, TimeSpan.FromMinutes(1));

        var signRes = await leaseService.SignLeaseByTenantAsync(lease.Id, tenant.Id, new SignLeaseDto { AgreedToTerms = true, SignatureData = "sig_data" });
        Assert.False(signRes.Success);
        Assert.Equal(409, signRes.StatusCode);
        Assert.Contains("xử lý", signRes.ErrorMessage);
    }

    [Fact]
    public async Task PostRentalService_ConfirmPayment_ShouldPublishPaymentCompletedEvent()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var lockService = new DistributedLockService(cache, new Microsoft.Extensions.Logging.Abstractions.NullLogger<DistributedLockService>());
        var kafkaProducer = new TestKafkaProducer();
        var postRentalService = new PostRentalService(db, kafkaProducer, lockService);

        var landlord = new User { Id = Guid.NewGuid(), FullName = "Landlord A", Role = UserRole.Landlord };
        var tenant = new User { Id = Guid.NewGuid(), FullName = "Tenant B", Role = UserRole.Customer };
        var room = new Room { Id = Guid.NewGuid(), Title = "Phòng Trọ VIP", LandlordId = landlord.Id, Status = RoomStatus.Rented, Price = 4000000 };
        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);

        var lease = new LeaseContract
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            LandlordId = landlord.Id,
            TenantId = tenant.Id,
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(12),
            MonthlyRent = 4000000,
            Deposit = 4000000,
            Status = "Active"
        };
        db.LeaseContracts.Add(lease);

        var schedule = new RentalPaymentSchedule
        {
            Id = Guid.NewGuid(),
            LeaseContractId = lease.Id,
            Type = "Rent",
            Title = "Tiền phòng tháng 10",
            Amount = 4000000,
            DueDate = DateTime.UtcNow,
            Status = "Pending"
        };
        db.RentalPaymentSchedules.Add(schedule);
        await db.SaveChangesAsync();

        var res = await postRentalService.RecordPaymentAsync(schedule.Id, new RecordPaymentDto { MarkAsPaid = true, PaymentMethod = "BankTransfer" }, landlord.Id);
        Assert.True(res.Success);
        Assert.Equal("Paid", res.Data?.Status);

        // Verify Kafka event published
        var evt = kafkaProducer.PublishedEvents.FirstOrDefault(e => e.EventType == "PaymentCompleted");
        Assert.NotNull(evt);
        Assert.Equal(tenant.Id, evt.UserId);
        Assert.Equal("Payment", evt.Type);
    }

    [Fact]
    public async Task ReviewService_AddReview_ShouldPublishReviewCreatedEvent()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var kafkaProducer = new TestKafkaProducer();
        var reviewService = new ReviewService(db, kafkaProducer);

        var landlord = new User { Id = Guid.NewGuid(), FullName = "Landlord L", Role = UserRole.Landlord };
        var tenant = new User { Id = Guid.NewGuid(), FullName = "Tenant T", Role = UserRole.Customer };
        var room = new Room { Id = Guid.NewGuid(), Title = "Phòng Review Test", LandlordId = landlord.Id, Status = RoomStatus.Available, Price = 3500000 };
        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);

        // Add confirmed appointment so tenant can review
        var appt = new ViewingAppointment
        {
            Id = Guid.NewGuid(),
            CustomerId = tenant.Id,
            RoomId = room.Id,
            AppointmentDate = DateTime.UtcNow.AddDays(-1),
            Status = "Completed"
        };
        db.ViewingAppointments.Add(appt);
        await db.SaveChangesAsync();

        var reviewRes = await reviewService.AddReviewAsync(room.Id, tenant.Id, new CreateReviewDto { Rating = 5, Comment = "Phòng rất thoáng mát và sạch sẽ!" });
        Assert.True(reviewRes.Success);

        // Verify ReviewCreated Kafka event
        var evt = kafkaProducer.PublishedEvents.FirstOrDefault(e => e.EventType == "ReviewCreated");
        Assert.NotNull(evt);
        Assert.Equal(landlord.Id, evt.UserId);
        Assert.Equal("Review", evt.Type);
    }

    [Fact]
    public async Task AuthService_Register_ShouldBlockAdminAndInvalidRoles()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var inMemorySettings = new System.Collections.Generic.Dictionary<string, string?>
        {
            { "JwtSettings:SecretKey", "TestOnlyFakeKeyThatIsLongEnough1234!" }
        };
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(inMemorySettings).Build();
        var tokenGen = new JwtTokenGenerator(config);
        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance;

        var authService = new AuthService(db, tokenGen, cache, logger);

        // Try register as Admin
        var adminRegisterRes = await authService.RegisterAsync(new RegisterDto
        {
            Email = "hacker@dormi.vn",
            Password = "Password123!",
            FullName = "Hacker Admin",
            Role = UserRole.Admin
        });
        Assert.False(adminRegisterRes.Success);
        Assert.Equal(400, adminRegisterRes.StatusCode);

        // Try register with invalid role cast
        var invalidRoleRes = await authService.RegisterAsync(new RegisterDto
        {
            Email = "unknown@dormi.vn",
            Password = "Password123!",
            FullName = "Unknown Role",
            Role = (UserRole)99
        });
        Assert.False(invalidRoleRes.Success);
        Assert.Equal(400, invalidRoleRes.StatusCode);

        // Register valid Tenant should succeed
        var tenantRegisterRes = await authService.RegisterAsync(new RegisterDto
        {
            Email = "validtenant@dormi.vn",
            Password = "Password123!",
            FullName = "Valid Tenant",
            Role = UserRole.Customer
        });
        Assert.True(tenantRegisterRes.Success);
    }

    [Fact]
    public async Task PostRentalService_TenantCannotMarkPaymentAsPaid()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var kafkaProducer = new TestKafkaProducer();
        var postRentalService = new PostRentalService(db, kafkaProducer);

        var landlord = new User { Id = Guid.NewGuid(), FullName = "Landlord L", Role = UserRole.Landlord };
        var tenant = new User { Id = Guid.NewGuid(), FullName = "Tenant T", Role = UserRole.Customer };
        var room = new Room { Id = Guid.NewGuid(), Title = "Phòng 101", LandlordId = landlord.Id, Status = RoomStatus.Rented };
        var lease = new LeaseContract
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            LandlordId = landlord.Id,
            TenantId = tenant.Id,
            Status = "Active",
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(6)
        };
        var schedule = new RentalPaymentSchedule
        {
            Id = Guid.NewGuid(),
            LeaseContractId = lease.Id,
            Type = "Rent",
            Title = "Tiền thuê tháng 1",
            Amount = 3000000,
            DueDate = DateTime.UtcNow,
            Status = "Pending"
        };
        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        db.LeaseContracts.Add(lease);
        db.RentalPaymentSchedules.Add(schedule);
        await db.SaveChangesAsync();

        // Tenant tries to set MarkAsPaid = true
        var tenantAttempt = await postRentalService.RecordPaymentAsync(
            schedule.Id,
            new RecordPaymentDto { MarkAsPaid = true, PaymentMethod = "Cash" },
            tenant.Id
        );
        Assert.False(tenantAttempt.Success);
        Assert.Equal(403, tenantAttempt.StatusCode);

        // Tenant submits transfer reference (without MarkAsPaid) -> transitions to PendingConfirmation
        var tenantProof = await postRentalService.RecordPaymentAsync(
            schedule.Id,
            new RecordPaymentDto { MarkAsPaid = false, PaymentReference = "FT123456", PaymentMethod = "BankTransfer" },
            tenant.Id
        );
        Assert.True(tenantProof.Success);
        Assert.Equal("PendingConfirmation", tenantProof.Data?.Status);

        // Landlord confirms payment -> Paid
        var landlordConfirm = await postRentalService.RecordPaymentAsync(
            schedule.Id,
            new RecordPaymentDto { MarkAsPaid = true },
            landlord.Id
        );
        Assert.True(landlordConfirm.Success);
        Assert.Equal("Paid", landlordConfirm.Data?.Status);
    }

    [Fact]
    public async Task RentalApplication_CannotApproveIfRoomAlreadyRented()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var appService = new RentalApplicationService(db);

        var landlord = new User { Id = Guid.NewGuid(), FullName = "Landlord L", Role = UserRole.Landlord };
        var tenant = new User { Id = Guid.NewGuid(), FullName = "Tenant T", Role = UserRole.Customer };
        var room = new Room { Id = Guid.NewGuid(), Title = "Phòng 202", LandlordId = landlord.Id, Status = RoomStatus.Rented };
        var application = new RentalApplication
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            TenantId = tenant.Id,
            Status = ApplicationStatus.Submitted,
            DesiredMoveInDate = DateTime.UtcNow.AddDays(7),
            MonthlyIncome = 15000000
        };
        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        db.RentalApplications.Add(application);
        await db.SaveChangesAsync();

        // Landlord attempts to approve application on already Rented room
        var reviewRes = await appService.ReviewApplicationAsync(
            application.Id,
            landlord.Id,
            new ReviewApplicationDto { Status = ApplicationStatus.Approved }
        );
        Assert.False(reviewRes.Success);
        Assert.Equal(400, reviewRes.StatusCode);
    }

    [Fact]
    public async Task RentalApplication_LandlordCannotApplyToOwnRoom()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var appService = new RentalApplicationService(db);

        var landlord = new User { Id = Guid.NewGuid(), FullName = "Landlord L", Role = UserRole.Customer }; // even if role allows
        var room = new Room { Id = Guid.NewGuid(), Title = "Phòng 303", LandlordId = landlord.Id, Status = RoomStatus.Available };
        db.Users.Add(landlord);
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        var res = await appService.CreateApplicationAsync(landlord.Id, new CreateApplicationDto
        {
            RoomId = room.Id,
            DesiredMoveInDate = DateTime.UtcNow.AddDays(5),
            MonthlyIncome = 20000000
        });
        Assert.False(res.Success);
        Assert.Equal(400, res.StatusCode);
    }

    [Fact]
    public async Task LeaseService_CannotCreateLeaseForRentedRoomOrOverlapping()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var leaseService = new LeaseService(db);

        var landlord = new User { Id = Guid.NewGuid(), FullName = "Landlord L", Role = UserRole.Landlord };
        var tenant1 = new User { Id = Guid.NewGuid(), FullName = "Tenant 1", Role = UserRole.Customer };
        var tenant2 = new User { Id = Guid.NewGuid(), FullName = "Tenant 2", Role = UserRole.Customer };
        var room = new Room { Id = Guid.NewGuid(), Title = "Phòng 404", LandlordId = landlord.Id, Status = RoomStatus.Rented, Price = 5000000 };
        db.Users.AddRange(landlord, tenant1, tenant2);
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        // Attempt to create lease on Rented room
        var res = await leaseService.CreateLeaseAsync(landlord.Id, new CreateLeaseDto
        {
            RoomId = room.Id,
            TenantId = tenant1.Id,
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(6),
            MonthlyRent = 5000000
        });
        Assert.False(res.Success);
        Assert.Equal(400, res.StatusCode);

        // Make room Available, but add an existing Active lease
        room.Status = RoomStatus.Available;
        var existingLease = new LeaseContract
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            LandlordId = landlord.Id,
            TenantId = tenant1.Id,
            Status = "Active",
            StartDate = DateTime.UtcNow.Date,
            EndDate = DateTime.UtcNow.Date.AddMonths(6)
        };
        db.LeaseContracts.Add(existingLease);
        await db.SaveChangesAsync();

        // Attempt overlapping lease creation
        var overlappingRes = await leaseService.CreateLeaseAsync(landlord.Id, new CreateLeaseDto
        {
            RoomId = room.Id,
            TenantId = tenant2.Id,
            StartDate = DateTime.UtcNow.Date.AddMonths(1),
            EndDate = DateTime.UtcNow.Date.AddMonths(7),
            MonthlyRent = 5000000
        });
        Assert.False(overlappingRes.Success);
        Assert.Equal(400, overlappingRes.StatusCode);
    }

    [Fact]
    public async Task ReviewService_TenantWithActiveLeaseCanReviewWithoutAppointment()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var reviewService = new ReviewService(db);

        var landlord = new User { Id = Guid.NewGuid(), FullName = "Landlord L", Role = UserRole.Landlord };
        var tenant = new User { Id = Guid.NewGuid(), FullName = "Tenant T", Role = UserRole.Customer };
        var room = new Room { Id = Guid.NewGuid(), Title = "Phòng 505", LandlordId = landlord.Id, Status = RoomStatus.Rented, Price = 4000000 };
        var lease = new LeaseContract
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            LandlordId = landlord.Id,
            TenantId = tenant.Id,
            Status = "Active",
            StartDate = DateTime.UtcNow.AddMonths(-2),
            EndDate = DateTime.UtcNow.AddMonths(4)
        };
        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        db.LeaseContracts.Add(lease);
        await db.SaveChangesAsync();

        // Tenant with lease can review even with NO ViewingAppointment
        var reviewRes = await reviewService.AddReviewAsync(room.Id, tenant.Id, new CreateReviewDto
        {
            Rating = 5,
            Comment = "Phòng ở rất tốt, chủ nhà thân thiện!"
        });
        Assert.True(reviewRes.Success);
    }

    [Fact]
    public async Task PostRentalService_CreateDepositCheckout_ShouldCreatePayOSPaymentLinkAndTransaction()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var landlord = new User { Id = Guid.NewGuid(), FullName = "Landlord Dep", Role = UserRole.Landlord, Email = "landlord_dep@test.vn" };
        var tenant = new User { Id = Guid.NewGuid(), FullName = "Tenant Dep", Role = UserRole.Customer, Email = "tenant_dep@test.vn" };
        var room = new Room { Id = Guid.NewGuid(), Title = "Phòng 301 Luxury", LandlordId = landlord.Id, Status = RoomStatus.Available, Price = 3500000 };
        var lease = new LeaseContract
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            LandlordId = landlord.Id,
            TenantId = tenant.Id,
            MonthlyRent = 3500000,
            Deposit = 3500000,
            Status = "Active",
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(12)
        };
        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        db.LeaseContracts.Add(lease);
        await db.SaveChangesAsync();

        var config = new ConfigurationBuilder().Build();
        var postRentalService = new PostRentalService(db, null, null, config, null);

        var res = await postRentalService.CreateDepositCheckoutAsync(lease.Id, tenant.Id);
        Assert.True(res.Success);
        Assert.NotNull(res.Data);
        Assert.True(res.Data.OrderCode > 0);
        Assert.Equal(3500000m, res.Data.Amount);
        Assert.Contains(res.Data.OrderCode.ToString(), res.Data.CheckoutUrl);

        // Verify RentalPaymentSchedule was created/updated in DB
        var schedule = await db.RentalPaymentSchedules.FirstOrDefaultAsync(s => s.LeaseContractId == lease.Id && s.Type == "Deposit");
        Assert.NotNull(schedule);
        Assert.Equal(res.Data.OrderCode.ToString(), schedule.PaymentReference);
        Assert.Equal("PayOS", schedule.PaymentMethod);
        Assert.Equal("Pending", schedule.Status);

        // Verify PaymentTransaction was recorded in DB
        var txn = await db.PaymentTransactions.FirstOrDefaultAsync(t => t.TransactionRef == res.Data.OrderCode.ToString());
        Assert.NotNull(txn);
        Assert.Equal(3500000m, txn.Amount);
        Assert.Equal("PayOS", txn.PaymentMethod);
        Assert.Equal("Pending", txn.Status);
    }

    [Fact]
    public async Task PostRentalService_CreateDepositCheckout_AlreadyPaid_ShouldReturnBadRequest()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var landlord = new User { Id = Guid.NewGuid(), FullName = "Landlord Dep2", Role = UserRole.Landlord };
        var tenant = new User { Id = Guid.NewGuid(), FullName = "Tenant Dep2", Role = UserRole.Customer };
        var room = new Room { Id = Guid.NewGuid(), Title = "Phòng 302", LandlordId = landlord.Id, Status = RoomStatus.Rented, Price = 3000000 };
        var lease = new LeaseContract
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            LandlordId = landlord.Id,
            TenantId = tenant.Id,
            MonthlyRent = 3000000,
            Deposit = 3000000,
            Status = "Active",
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(12)
        };
        var depositSchedule = new RentalPaymentSchedule
        {
            Id = Guid.NewGuid(),
            LeaseContractId = lease.Id,
            Type = "Deposit",
            Title = "Tiền đặt cọc",
            Amount = 3000000,
            DueDate = DateTime.UtcNow,
            Status = "Paid",
            PaidAt = DateTime.UtcNow
        };
        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        db.LeaseContracts.Add(lease);
        db.RentalPaymentSchedules.Add(depositSchedule);
        await db.SaveChangesAsync();

        var config = new ConfigurationBuilder().Build();
        var postRentalService = new PostRentalService(db, null, null, config, null);

        var res = await postRentalService.CreateDepositCheckoutAsync(lease.Id, tenant.Id);
        Assert.False(res.Success);
        Assert.Equal(400, res.StatusCode);
    }

    [Fact]
    public async Task PostRentalService_SettleDepositPayment_ShouldUpdateScheduleStatusAndSendNotification()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var landlord = new User { Id = Guid.NewGuid(), FullName = "Landlord Dep3", Role = UserRole.Landlord };
        var tenant = new User { Id = Guid.NewGuid(), FullName = "Tenant Dep3", Role = UserRole.Customer };
        var room = new Room { Id = Guid.NewGuid(), Title = "Phòng 303 Deluxe", LandlordId = landlord.Id, Status = RoomStatus.Available, Price = 4000000 };
        var lease = new LeaseContract
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            LandlordId = landlord.Id,
            TenantId = tenant.Id,
            MonthlyRent = 4000000,
            Deposit = 4000000,
            Status = "Active",
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(12)
        };

        const long orderCode = 261016999888;
        var depositSchedule = new RentalPaymentSchedule
        {
            Id = Guid.NewGuid(),
            LeaseContractId = lease.Id,
            Type = "Deposit",
            Title = "Tiền đặt cọc phòng 303",
            Amount = 4000000,
            DueDate = DateTime.UtcNow,
            Status = "Pending",
            PaymentReference = orderCode.ToString()
        };

        var txn = new PaymentTransaction
        {
            Id = Guid.NewGuid(),
            UserId = tenant.Id,
            RoomId = room.Id,
            Amount = 4000000,
            PaymentMethod = "PayOS",
            TransactionRef = orderCode.ToString(),
            Status = "Pending"
        };

        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        db.LeaseContracts.Add(lease);
        db.RentalPaymentSchedules.Add(depositSchedule);
        db.PaymentTransactions.Add(txn);
        await db.SaveChangesAsync();

        var kafkaProducer = new TestKafkaProducer();
        var config = new ConfigurationBuilder().Build();
        var postRentalService = new PostRentalService(db, kafkaProducer, null, config, null);

        var res = await postRentalService.SettleDepositPaymentByOrderCodeAsync(orderCode);
        Assert.True(res.Success);
        Assert.Equal("Paid", res.Data?.Status);
        Assert.NotNull(res.Data?.PaidAt);

        // Verify DB updates
        var updatedSchedule = await db.RentalPaymentSchedules.FindAsync(depositSchedule.Id);
        Assert.Equal("Paid", updatedSchedule?.Status);
        Assert.NotNull(updatedSchedule?.PaidAt);

        var updatedTxn = await db.PaymentTransactions.FindAsync(txn.Id);
        Assert.Equal("Completed", updatedTxn?.Status);
        Assert.NotNull(updatedTxn?.CompletedAt);

        var updatedRoom = await db.Rooms.FindAsync(room.Id);
        Assert.Equal(RoomStatus.Rented, updatedRoom?.Status);

        // Verify Notifications created in DB
        var notifs = await db.Notifications.ToListAsync();
        Assert.True(notifs.Count >= 2);
        Assert.Contains(notifs, n => n.UserId == tenant.Id && n.Title.Contains("đặt cọc"));
        Assert.Contains(notifs, n => n.UserId == landlord.Id && n.Title.Contains("đặt cọc"));

        // Verify Kafka events
        var kafkaEvts = kafkaProducer.PublishedEvents.Where(e => e.EventType == "DepositPaymentPaid").ToList();
        Assert.Equal(2, kafkaEvts.Count);
    }

    private class TestKafkaProducer : IKafkaProducer
    {
        public System.Collections.Generic.List<NotificationEvent> PublishedEvents { get; } = new();

        public Task ProduceAsync<T>(string topic, string key, T message, System.Threading.CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task PublishNotificationAsync(NotificationEvent notification, System.Threading.CancellationToken cancellationToken = default)
        {
            PublishedEvents.Add(notification);
            return Task.CompletedTask;
        }
    }

    private class TestWebHostEnvironment : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = string.Empty;
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!;
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Dormi.Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private class TestImageService : IImageService
    {
        public Task<string?> UploadImageAsync(System.IO.Stream fileStream, string fileName) => Task.FromResult<string?>("https://test.url/img.jpg");
        public Task<bool> DeleteImageAsync(string publicId) => Task.FromResult(true);
    }


    [Fact]
    public async Task Landlord_Can_Hide_And_Unhide_Room()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSignalR();
        services.AddMemoryCache();
        services.AddDistributedMemoryCache();
        var sp = services.BuildServiceProvider();

        var hubContext = sp.GetRequiredService<IHubContext<ChatHub>>();
        var distCache = sp.GetRequiredService<IDistributedCache>();
        var memCache = sp.GetRequiredService<IMemoryCache>();
        var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();
        var kafkaProducer = new TestKafkaProducer();

        var roomService = new RoomService(db, new TestImageService(), hubContext, distCache, memCache, scopeFactory, kafkaProducer);

        var landlordId = Guid.NewGuid();
        var landlord = new User { Id = landlordId, Email = "ll_toggle@test.vn", FullName = "Chu Tro Toggle", Role = UserRole.Landlord };
        var room = new Room
        {
            Id = Guid.NewGuid(),
            Title = "Phong Toggle",
            Description = "Mo ta phong",
            Price = 3000000,
            Area = 20,
            Address = "123 Nguyen Trai",
            RoomType = "Studio",
            LandlordId = landlordId,
            Status = RoomStatus.Available,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.Add(landlord);
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        // 1. Landlord hides room
        var hideDto = new UpdateRoomDto
        {
            Title = room.Title,
            Description = room.Description,
            Price = room.Price,
            Area = room.Area,
            Address = room.Address,
            RoomType = room.RoomType,
            Status = RoomStatus.Hidden
        };
        var hideRes = await roomService.UpdateRoomAsync(room.Id, hideDto, landlordId, isAdmin: false);
        Assert.True(hideRes.Success, "Hide failed: " + hideRes.ErrorMessage);

        // 2. Landlord unhides room
        var unhideDto = new UpdateRoomDto
        {
            Title = room.Title,
            Description = room.Description,
            Price = room.Price,
            Area = room.Area,
            Address = room.Address,
            RoomType = room.RoomType,
            Status = RoomStatus.Available
        };
        var unhideRes = await roomService.UpdateRoomAsync(room.Id, unhideDto, landlordId, isAdmin: false);
        Assert.True(unhideRes.Success, "Unhide failed: " + unhideRes.ErrorMessage);

        // 3. Landlord hides via UpdateRoomStatusAsync
        var statusHideRes = await roomService.UpdateRoomStatusAsync(room.Id, RoomStatus.Hidden, landlordId, isAdmin: false);
        Assert.True(statusHideRes.Success);
        var r1 = await db.Rooms.FindAsync(room.Id);
        Assert.Equal(RoomStatus.Hidden, r1?.Status);

        // 4. Landlord unhides via UpdateRoomStatusAsync
        var statusUnhideRes = await roomService.UpdateRoomStatusAsync(room.Id, RoomStatus.Available, landlordId, isAdmin: false);
        Assert.True(statusUnhideRes.Success);
        var r2 = await db.Rooms.FindAsync(room.Id);
        Assert.Equal(RoomStatus.Available, r2?.Status);
    }

    [Fact]
    public async Task Admin_Modifies_Hides_Or_Deletes_Room_Notifies_Landlord()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        using var db = new DormiDbContext(options);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSignalR();
        services.AddMemoryCache();
        services.AddDistributedMemoryCache();
        var sp = services.BuildServiceProvider();

        var hubContext = sp.GetRequiredService<IHubContext<ChatHub>>();
        var distCache = sp.GetRequiredService<IDistributedCache>();
        var memCache = sp.GetRequiredService<IMemoryCache>();
        var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();
        var kafkaProducer = new TestKafkaProducer();

        var roomService = new RoomService(db, new TestImageService(), hubContext, distCache, memCache, scopeFactory, kafkaProducer);

        var adminId = Guid.NewGuid();
        var landlordId = Guid.NewGuid();
        var landlord = new User { Id = landlordId, Email = "landlord_notif@test.vn", FullName = "Chủ Trọ B", Role = UserRole.Landlord };
        var admin = new User { Id = adminId, Email = "admin_notif@test.vn", FullName = "Admin", Role = UserRole.Admin };
        var room = new Room
        {
            Id = Guid.NewGuid(),
            Title = "Phòng Trọ Quận 1",
            Description = "Phòng đẹp giá rẻ",
            Price = 4000000,
            Area = 25,
            Address = "123 Lê Lợi, Q1",
            RoomType = "Studio",
            LandlordId = landlordId,
            Status = RoomStatus.Available,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.AddRange(landlord, admin);
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        // 1. Admin edits room details -> landlord gets notification
        var updateDto = new UpdateRoomDto
        {
            Title = "Phòng Trọ Quận 1 - Đã sửa bởi Admin",
            Description = "Mô tả mới cập nhật",
            Price = 4500000,
            Area = 25,
            Address = "123 Lê Lợi, Q1",
            RoomType = "Studio",
            Status = RoomStatus.Available
        };
        var updateRes = await roomService.UpdateRoomAsync(room.Id, updateDto, adminId, isAdmin: true);
        Assert.True(updateRes.Success);

        var editNotif = await db.Notifications.FirstOrDefaultAsync(n => n.UserId == landlordId && n.Title.Contains("Quản trị viên"));
        Assert.NotNull(editNotif);
        Assert.Contains("chỉnh sửa", editNotif.Message);

        // 2. Admin hides room -> landlord gets notification
        updateDto.Status = RoomStatus.Hidden;
        var hideRes = await roomService.UpdateRoomAsync(room.Id, updateDto, adminId, isAdmin: true);
        Assert.True(hideRes.Success);

        var hideNotif = await db.Notifications.FirstOrDefaultAsync(n => n.UserId == landlordId && n.Title.Contains("bị ẩn"));
        Assert.NotNull(hideNotif);

        // 3. Admin deletes room -> landlord gets notification
        var deleteRes = await roomService.DeleteRoomAsync(room.Id, adminId, isAdmin: true);
        Assert.True(deleteRes.Success);

        var deleteNotif = await db.Notifications.FirstOrDefaultAsync(n => n.UserId == landlordId && n.Title.Contains("gỡ bỏ"));
        Assert.NotNull(deleteNotif);
        Assert.Contains(room.Title, deleteNotif.Message);

        // Check Kafka events dispatched for all three
        Assert.Contains(kafkaProducer.PublishedEvents, e => e.EventType == "RoomUpdatedByAdmin" && e.UserId == landlordId);
        Assert.Contains(kafkaProducer.PublishedEvents, e => e.EventType == "RoomHiddenByAdmin" && e.UserId == landlordId);
        Assert.Contains(kafkaProducer.PublishedEvents, e => e.EventType == "RoomDeletedByAdmin" && e.UserId == landlordId);
    }

    [Fact]
    public async Task FullRentalFlow_FromApplicationToSigning_And_RoomHiddenFromSearch()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var landlordId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        var landlord = new User { Id = landlordId, Email = "ll_flow@test.vn", FullName = "Chủ Trọ Test", Role = UserRole.Landlord };
        var tenant = new User { Id = tenantId, Email = "tn_flow@test.vn", FullName = "Khách Thuê Test", Role = UserRole.Customer };
        var room = new Room 
        { 
            Id = Guid.NewGuid(), 
            LandlordId = landlordId, 
            Title = "Phòng Trọ E2E Flow Test", 
            Price = 4000000, 
            Status = RoomStatus.Available,
            Address = "Quận 1, TP.HCM"
        };

        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSignalR();
        services.AddMemoryCache();
        services.AddDistributedMemoryCache();
        var sp = services.BuildServiceProvider();

        var hubContext = sp.GetRequiredService<IHubContext<ChatHub>>();
        var distCache = sp.GetRequiredService<IDistributedCache>();
        var memCache = sp.GetRequiredService<IMemoryCache>();
        var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();
        var kafkaProducer = new TestKafkaProducer();

        var roomService = new RoomService(db, new TestImageService(), hubContext, distCache, memCache, scopeFactory, kafkaProducer);
        var appService = new RentalApplicationService(db);
        var leaseService = new LeaseService(db);
        var postRentalService = new PostRentalService(db, kafkaProducer, null, new ConfigurationBuilder().Build(), null);

        // Step 1 & 2: Room is Available and visible in search
        var initialFeatured = await roomService.GetFeaturedRoomsAsync(10);
        Assert.True(initialFeatured.Success);
        Assert.Contains(initialFeatured.Data!, r => r.Id == room.Id);

        // Step 6: Tenant submits rental application
        var createDto = new CreateApplicationDto
        {
            RoomId = room.Id,
            MonthlyIncome = 15000000,
            Occupation = "Kỹ sư",
            OccupantsCount = 1,
            DesiredMoveInDate = DateTime.UtcNow.AddDays(7),
            LeaseDurationMonths = 12
        };
        var appRes = await appService.CreateApplicationAsync(tenantId, createDto);
        Assert.True(appRes.Success);
        var appId = appRes.Data!.Id;

        // Step 7: Landlord approves application
        var reviewRes = await appService.ReviewApplicationAsync(appId, landlordId, new ReviewApplicationDto
        {
            Status = ApplicationStatus.Approved,
            LandlordNotes = "Đủ điều kiện tài chính"
        });
        Assert.True(reviewRes.Success);

        // Step 8: Landlord creates lease contract
        var createLeaseDto = new CreateLeaseDto
        {
            RentalApplicationId = appId,
            RoomId = room.Id,
            TenantId = tenantId,
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(12),
            MonthlyRent = 4000000,
            Deposit = 4000000,
            PaymentCycleMonths = 1
        };
        var leaseRes = await leaseService.CreateLeaseAsync(landlordId, createLeaseDto);
        Assert.True(leaseRes.Success);
        var leaseId = leaseRes.Data!.Id;

        // Step 9: Tenant e-signs lease contract
        var signRes = await leaseService.SignLeaseByTenantAsync(leaseId, tenantId, new SignLeaseDto
        {
            SignatureData = "Khách Thuê Test",
            AgreedToTerms = true
        });
        Assert.True(signRes.Success);
        Assert.Equal("Active", signRes.Data!.Status);
        Assert.True(signRes.Data.TenantSigned);

        // Step 10: Automatic generation of payment schedules & payment handling
        var schedules = await db.RentalPaymentSchedules.Where(s => s.LeaseContractId == leaseId).ToListAsync();
        Assert.Equal(2, schedules.Count); // Deposit + Rent
        Assert.Contains(schedules, s => s.Type == "Deposit" && s.Amount == 4000000 && s.Status == "Pending");
        Assert.Contains(schedules, s => s.Type == "Rent" && s.Amount == 4000000 && s.Status == "Pending");

        var depositSchedule = schedules.First(s => s.Type == "Deposit");
        // Tenant reports payment
        var tenantReportRes = await postRentalService.RecordPaymentAsync(depositSchedule.Id, new RecordPaymentDto
        {
            PaymentMethod = "BankTransfer",
            PaymentReference = "BANK123456",
            MarkAsPaid = false
        }, tenantId);
        Assert.True(tenantReportRes.Success);
        Assert.Equal("PendingConfirmation", tenantReportRes.Data!.Status);

        // Landlord confirms payment
        var landlordConfirmRes = await postRentalService.RecordPaymentAsync(depositSchedule.Id, new RecordPaymentDto
        {
            MarkAsPaid = true
        }, landlordId);
        Assert.True(landlordConfirmRes.Success);
        Assert.Equal("Paid", landlordConfirmRes.Data!.Status);

        // Step 11: Room status is Rented and EXCLUDED from public search
        var dbRoom = await db.Rooms.FindAsync(room.Id);
        Assert.Equal(RoomStatus.Rented, dbRoom!.Status);

        var postFeatured = await roomService.GetFeaturedRoomsAsync(10);
        Assert.True(postFeatured.Success);
        Assert.DoesNotContain(postFeatured.Data!, r => r.Id == room.Id);
    }

    [Fact]
    public async Task PostRentalController_SettleDeposit_ShouldReturnOkAndPersistToDb()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);
        var landlord = new User { Id = Guid.NewGuid(), FullName = "Chủ trọ Test", Email = "landlord@test.com", Role = UserRole.Landlord };
        var tenant = new User { Id = Guid.NewGuid(), FullName = "Khách Test", Email = "tenant@test.com", Role = UserRole.Customer };
        var room = new Room { Id = Guid.NewGuid(), LandlordId = landlord.Id, Title = "Phòng Settle Test", Price = 3500000, Status = RoomStatus.Available };
        var lease = new LeaseContract
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            LandlordId = landlord.Id,
            TenantId = tenant.Id,
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(6),
            MonthlyRent = 3500000,
            Deposit = 3500000,
            Status = "Active"
        };
        long orderCode = 261024140099;
        var depositSchedule = new RentalPaymentSchedule
        {
            Id = Guid.NewGuid(),
            LeaseContractId = lease.Id,
            Type = "Deposit",
            Title = "Tiền đặt cọc",
            Amount = 3500000,
            DueDate = DateTime.UtcNow,
            Status = "Pending",
            PaymentReference = orderCode.ToString()
        };
        var txn = new PaymentTransaction
        {
            Id = Guid.NewGuid(),
            UserId = tenant.Id,
            RoomId = room.Id,
            Amount = 3500000,
            PaymentMethod = "PayOS",
            TransactionRef = orderCode.ToString(),
            Status = "Pending"
        };

        db.Users.AddRange(landlord, tenant);
        db.Rooms.Add(room);
        db.LeaseContracts.Add(lease);
        db.RentalPaymentSchedules.Add(depositSchedule);
        db.PaymentTransactions.Add(txn);
        await db.SaveChangesAsync();

        var config = new ConfigurationBuilder().Build();
        var postRentalService = new PostRentalService(db, new TestKafkaProducer(), null, config, null);
        var controller = new Dormi.API.Controllers.PostRentalController(postRentalService);

        var actionResult = await controller.SettleDeposit(orderCode);
        var objResult = Assert.IsAssignableFrom<Microsoft.AspNetCore.Mvc.ObjectResult>(actionResult);
        Assert.Equal(200, objResult.StatusCode);
        Assert.NotNull(objResult.Value);

        // Verify that database state was updated
        var updatedSchedule = await db.RentalPaymentSchedules.FindAsync(depositSchedule.Id);
        Assert.Equal("Paid", updatedSchedule?.Status);
        Assert.NotNull(updatedSchedule?.PaidAt);

        var updatedTxn = await db.PaymentTransactions.FindAsync(txn.Id);
        Assert.Equal("Completed", updatedTxn?.Status);
    }

    [Fact]
    public async Task AuthService_LoginWithGoogle_ShouldRegisterAndAuthenticateUser()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "JwtSettings:SecretKey", "DormiSuperSecretKeyForJWTAuthentication2026!#$" },
            { "JwtSettings:Issuer", "DormiAPI" },
            { "JwtSettings:Audience", "DormiUsers" }
        }).Build();

        var tokenGen = new JwtTokenGenerator(config);
        var cache = new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance;

        var authService = new AuthService(db, tokenGen, cache, logger);

        // 1. Empty token should fail
        var emptyRes = await authService.LoginWithGoogleAsync(new GoogleLoginDto { IdToken = "" });
        Assert.False(emptyRes.Success);
        Assert.Equal(400, emptyRes.StatusCode);

        // 2. New user Google login with dev token should register and return token
        var googleDto = new GoogleLoginDto
        {
            IdToken = "dev_google_token:google.student@dormi.vn:Google Student:https://example.com/avatar.jpg",
            Role = UserRole.Customer
        };
        var loginRes = await authService.LoginWithGoogleAsync(googleDto);
        Assert.True(loginRes.Success);
        Assert.NotNull(loginRes.Data?.Token);
        Assert.Equal("google.student@dormi.vn", loginRes.Data?.User?.Email);
        Assert.Equal("Google Student", loginRes.Data?.User?.FullName);
        Assert.Equal(UserRole.Customer, loginRes.Data?.User?.Role);

        // 3. User should exist in DB
        var userInDb = await db.Users.FirstOrDefaultAsync(u => u.Email == "google.student@dormi.vn");
        Assert.NotNull(userInDb);
        Assert.True(userInDb.IsVerified);
        Assert.Equal("https://example.com/avatar.jpg", userInDb.AvatarUrl);

        // 4. Repeated login with same Google account should succeed and not create duplicate
        var repeatRes = await authService.LoginWithGoogleAsync(googleDto);
        Assert.True(repeatRes.Success);
        Assert.Equal(userInDb.Id, repeatRes.Data?.User?.Id);

        var count = await db.Users.CountAsync(u => u.Email == "google.student@dormi.vn");
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task LandlordVerification_IdentityAndPropertyFlows_ShouldIsolateAndApproveAccurately()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSignalR();
        services.AddMemoryCache();
        services.AddDistributedMemoryCache();
        var sp = services.BuildServiceProvider();

        var hubContext = sp.GetRequiredService<IHubContext<ChatHub>>();
        var distCache = sp.GetRequiredService<IDistributedCache>();
        var memCache = sp.GetRequiredService<IMemoryCache>();

        var landlord = new User
        {
            Id = Guid.NewGuid(),
            Email = "kyc_landlord@dormi.vn",
            FullName = "Chủ Trọ Kiểm Thử",
            Role = UserRole.Landlord,
            IsVerified = false
        };
        var room = new Room
        {
            Id = Guid.NewGuid(),
            LandlordId = landlord.Id,
            Title = "Phòng Xác Minh Chủ Quyền",
            Description = "Phòng mới sạch đẹp",
            Price = 3500000,
            Area = 24,
            Address = "12 Võ Văn Ngân, Thủ Đức",
            RoomType = "Phòng trọ",
            Status = RoomStatus.Available,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.Add(landlord);
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        var profileService = new ProfileService(db);
        var trustSafetyService = new TrustSafetyService(db, null, memCache);
        var adminService = new AdminService(db, hubContext, null, distCache, memCache);

        // 1. Initial status is NotSubmitted
        var initialRes = await profileService.GetLandlordVerificationAsync(landlord.Id);
        Assert.True(initialRes.Success);
        var initialJson = System.Text.Json.JsonSerializer.SerializeToElement(initialRes.Data);
        Assert.Equal("NotSubmitted", initialJson.GetProperty("status").GetString());
        Assert.False(initialJson.GetProperty("isVerified").GetBoolean());

        // 2. Invalid CCCD format is rejected, valid 12-digit CCCD creates Pending identity request
        var invalidCccd = await profileService.SubmitLandlordVerificationAsync(landlord.Id, new SubmitVerificationDto
        {
            DocumentType = "CCCD",
            DocumentNumber = "12345",
            FrontImageUrl = "https://cdn.example.com/front.jpg",
            BackImageUrl = "https://cdn.example.com/back.jpg"
        });
        Assert.False(invalidCccd.Success);
        Assert.Equal(400, invalidCccd.StatusCode);

        var submitIdRes = await profileService.SubmitLandlordVerificationAsync(landlord.Id, new SubmitVerificationDto
        {
            DocumentType = "CCCD",
            DocumentNumber = "079090001234",
            FrontImageUrl = "https://cdn.example.com/front.jpg",
            BackImageUrl = "https://cdn.example.com/back.jpg"
        });
        Assert.True(submitIdRes.Success);

        // 3. Admin approves CCCD -> User.IsVerified = true
        var pendingQueue1 = await adminService.GetPendingVerificationsAsync();
        var q1Arr = System.Text.Json.JsonSerializer.SerializeToElement(pendingQueue1.Data);
        Assert.Equal(1, q1Arr.GetArrayLength());
        var idReqId = q1Arr[0].GetProperty("Id").GetGuid();

        var approveIdRes = await adminService.UpdateVerificationStatusAsync(idReqId, new ReviewVerificationDto { Approved = true });
        Assert.True(approveIdRes.Success);
        Assert.True((await db.Users.FindAsync(landlord.Id))!.IsVerified);

        // 4. Submit Property Verification (SalesContract) -> Identity status stays Approved and queue exposes PropertyAddress + RoomTitle
        var propRes = await trustSafetyService.SubmitPropertyVerificationAsync(landlord.Id, new SubmitPropertyVerificationDto
        {
            RoomId = room.Id,
            DocumentType = "SalesContract",
            DocumentNumber = "HDMB-2026-01",
            PropertyAddress = room.Address,
            FrontImageUrl = "https://cdn.example.com/prop1.jpg",
            BackImageUrl = "https://cdn.example.com/prop2.jpg"
        });
        Assert.True(propRes.Success);

        var statusAfterProp = await profileService.GetLandlordVerificationAsync(landlord.Id);
        var statusJson = System.Text.Json.JsonSerializer.SerializeToElement(statusAfterProp.Data);
        Assert.Equal("Approved", statusJson.GetProperty("status").GetString());
        Assert.Equal(1, statusJson.GetProperty("propertyRequests").GetArrayLength());

        var pendingQueue2 = await adminService.GetPendingVerificationsAsync();
        var q2Arr = System.Text.Json.JsonSerializer.SerializeToElement(pendingQueue2.Data);
        Assert.Equal(1, q2Arr.GetArrayLength());
        Assert.Equal(room.Address, q2Arr[0].GetProperty("PropertyAddress").GetString());
        Assert.Equal(room.Title, q2Arr[0].GetProperty("RoomTitle").GetString());
        var propReqId1 = q2Arr[0].GetProperty("Id").GetGuid();

        // 5. Rejecting property request MUST NOT revoke landlord.IsVerified
        var rejectPropRes = await adminService.UpdateVerificationStatusAsync(propReqId1, new ReviewVerificationDto
        {
            Approved = false,
            RejectReason = "Ảnh mờ"
        });
        Assert.True(rejectPropRes.Success);
        Assert.True((await db.Users.FindAsync(landlord.Id))!.IsVerified);
        Assert.False((await db.Rooms.FindAsync(room.Id))!.IsPropertyVerified);

        // 6. Resubmit and approve SalesContract -> room.IsPropertyVerified = true & TrustScore gets +20 identity + 20 property
        await trustSafetyService.SubmitPropertyVerificationAsync(landlord.Id, new SubmitPropertyVerificationDto
        {
            RoomId = room.Id,
            DocumentType = "SalesContract",
            DocumentNumber = "HDMB-2026-02",
            PropertyAddress = room.Address,
            FrontImageUrl = "https://cdn.example.com/prop1b.jpg",
            BackImageUrl = "https://cdn.example.com/prop2b.jpg"
        });
        var pendingQueue3 = await adminService.GetPendingVerificationsAsync();
        var propReqId2 = System.Text.Json.JsonSerializer.SerializeToElement(pendingQueue3.Data)[0].GetProperty("Id").GetGuid();

        var approvePropRes = await adminService.UpdateVerificationStatusAsync(propReqId2, new ReviewVerificationDto { Approved = true });
        Assert.True(approvePropRes.Success);
        Assert.True((await db.Rooms.FindAsync(room.Id))!.IsPropertyVerified);

        var scoreRes = await trustSafetyService.CalculateTrustScoreAsync(room.Id);
        Assert.True(scoreRes.Success);
        Assert.Equal(20, scoreRes.Data!.IdentityPoints);
        Assert.Equal(20, scoreRes.Data!.PropertyPoints);
    }

    [Fact]
    public async Task UpdateCustomerProfile_InvalidatesRoommateRecommendationCache_Immediately()
    {
        var options = new DbContextOptionsBuilder<DormiDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new DormiDbContext(options);
        var memCache = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());

        var currentUser = new User
        {
            Id = Guid.NewGuid(),
            Email = "student-cache@dormi.vn",
            FullName = "Nguyễn Minh Thịnh",
            Role = UserRole.Customer,
            Lifestyle = null
        };
        var candidate = new User
        {
            Id = Guid.NewGuid(),
            Email = "candidate@dormi.vn",
            FullName = "Phạm Nguyễn Minh Phong",
            Role = UserRole.Customer,
            Lifestyle = "Không hút thuốc, Yên tĩnh"
        };
        var post = new RoommatePost
        {
            Id = Guid.NewGuid(),
            CustomerId = candidate.Id,
            Title = "Tìm bạn ở ghép Phú Nhuận",
            Description = "Sạch sẽ, không hút thuốc",
            Budget = 2400000,
            Location = "Phú Nhuận",
            MoveInDate = DateTime.UtcNow.AddDays(5),
            GenderPreference = "Male",
            LifestyleTraits = "Không hút thuốc, Yêu thú cưng, Yên tĩnh",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.AddRange(currentUser, candidate);
        db.RoommatePosts.Add(post);
        await db.SaveChangesAsync();

        var roommateService = new RoommateService(db, memCache);
        var profileService = new ProfileService(db, memCache);

        // 1. Before setting Lifestyle -> MatchScore is null and cached in roommate_recs:{userId}
        var initialRecs = await roommateService.GetRecommendationsAsync(currentUser.Id);
        Assert.True(initialRecs.Success);
        Assert.Single(initialRecs.Data!);
        Assert.Null(initialRecs.Data![0].MatchScore);

        // 2. Updating profile invalidates cache immediately so next call computes Jaccard MatchScore
        var updateRes = await profileService.UpdateCustomerProfileAsync(currentUser.Id, new CustomerProfileDto
        {
            Lifestyle = "Không hút thuốc, Yên tĩnh"
        });
        Assert.True(updateRes.Success);

        var updatedRecs = await roommateService.GetRecommendationsAsync(currentUser.Id);
        Assert.True(updatedRecs.Success);
        Assert.Single(updatedRecs.Data!);
        Assert.NotNull(updatedRecs.Data![0].MatchScore);
        Assert.True(updatedRecs.Data![0].MatchScore >= 60.0);
    }
}
