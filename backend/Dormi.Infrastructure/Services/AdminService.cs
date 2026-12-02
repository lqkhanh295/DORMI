using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dormi.Application.Common;
using Dormi.Application.DTOs;
using Dormi.Application.Interfaces;
using Dormi.Domain.Entities;
using Dormi.Domain.Enums;
using Dormi.Infrastructure.Data;
using Dormi.Infrastructure.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace Dormi.Infrastructure.Services;

public class AdminService : IAdminService
{
    private readonly DormiDbContext _db;
    private readonly IHubContext<ChatHub> _hubContext;
    private readonly IKafkaProducer? _kafkaProducer;
    private readonly Microsoft.Extensions.Caching.Distributed.IDistributedCache? _cache;
    private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _memoryCache;

    public AdminService(
        DormiDbContext db, 
        IHubContext<ChatHub> hubContext, 
        IKafkaProducer? kafkaProducer = null,
        Microsoft.Extensions.Caching.Distributed.IDistributedCache? cache = null,
        Microsoft.Extensions.Caching.Memory.IMemoryCache? memoryCache = null)
    {
        _db = db;
        _hubContext = hubContext;
        _kafkaProducer = kafkaProducer;
        _cache = cache;
        _memoryCache = memoryCache;
    }

    public async Task<ServiceResult<AdminStatsDto>> GetStatsAsync()
    {
        var totalUsers = await _db.Users.CountAsync();
        var totalCustomers = await _db.Users.CountAsync(u => u.Role == UserRole.Customer);
        var totalLandlords = await _db.Users.CountAsync(u => u.Role == UserRole.Landlord);
        var totalRooms = await _db.Rooms.CountAsync();
        var pendingVerifications = await _db.VerificationRequests.CountAsync(r => r.Status == "Pending");
        var totalAppointments = await _db.ViewingAppointments.CountAsync();

        var pendingRooms = await _db.Rooms.CountAsync(r => r.Status == RoomStatus.PendingApproval);
        var openReports = await _db.RoomReports.CountAsync(r => r.Status == "Pending");

        var realRevenue = await _db.PaymentTransactions
            .Where(t => t.Status == "Completed")
            .SumAsync(t => (decimal?)t.Amount) ?? 0m;

        var stats = new AdminStatsDto
        {
            TotalUsers = totalUsers,
            TotalCustomers = totalCustomers,
            TotalLandlords = totalLandlords,
            TotalRooms = totalRooms,
            PendingVerifications = pendingVerifications,
            PendingRooms = pendingRooms,
            OpenReports = openReports,
            TotalAppointments = totalAppointments,
            TotalRevenue = realRevenue
        };

        return ServiceResult<AdminStatsDto>.Ok(stats);
    }

    public async Task<ServiceResult<List<UserModerationDto>>> GetUsersAsync(UserRole? role)
    {
        var query = _db.Users.AsQueryable();

        if (role.HasValue)
        {
            query = query.Where(u => u.Role == role.Value);
        }

        var users = await query
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new UserModerationDto
            {
                Id = u.Id,
                Email = u.Email,
                FullName = u.FullName,
                Role = u.Role,
                IsVerifiedLandlord = u.IsVerified,
                CreatedAt = u.CreatedAt
            })
            .ToListAsync();

        return ServiceResult<List<UserModerationDto>>.Ok(users);
    }

    public async Task<ServiceResult<object>> GetPendingVerificationsAsync()
    {
        var verifications = await _db.VerificationRequests
            .Include(v => v.User)
            .Include(v => v.Room)
            .Where(v => v.Status == "Pending")
            .OrderByDescending(v => v.SubmittedAt)
            .Select(v => new
            {
                Id = v.Id,
                RequestId = v.Id,
                UserId = v.UserId,
                LandlordId = v.UserId,
                RoomId = v.RoomId,
                RoomTitle = v.Room != null ? v.Room.Title : null,
                PropertyAddress = v.PropertyAddress,
                FullName = v.User.FullName,
                Email = v.User.Email,
                PhoneNumber = v.User.PhoneNumber,
                DocumentType = v.DocumentType,
                DocumentNumber = v.DocumentNumber,
                FrontImageUrl = v.FrontImageUrl,
                BackImageUrl = v.BackImageUrl,
                Status = v.Status,
                SubmittedAt = v.SubmittedAt
            })
            .ToListAsync();

        return ServiceResult<object>.Ok(verifications);
    }

    public async Task<ServiceResult<object>> UpdateVerificationStatusAsync(Guid id, ReviewVerificationDto dto)
    {
        var request = await _db.VerificationRequests
            .Include(r => r.User)
            .Where(r => (r.Id == id || r.UserId == id) && r.Status == "Pending")
            .OrderByDescending(r => r.SubmittedAt)
            .FirstOrDefaultAsync();

        User? landlord = null;
        if (request != null)
        {
            landlord = request.User ?? await _db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId && u.Role == UserRole.Landlord);
        }
        else
        {
            landlord = await _db.Users.FirstOrDefaultAsync(u => u.Id == id && u.Role == UserRole.Landlord);
        }

        if (landlord == null && request == null)
        {
            return ServiceResult<object>.NotFound("Không tìm thấy thông tin yêu cầu xác minh hoặc chủ trọ.");
        }

        bool isPropertyRequest = request != null && VerificationDocumentTypes.IsPropertyDocument(request.DocumentType);

        // Only identity verification (CCCD/Passport/BusinessLicense) controls User.IsVerified.
        if (!isPropertyRequest && landlord != null)
        {
            landlord.IsVerified = dto.Approved;
        }

        if (request != null)
        {
            request.Status = dto.Approved ? "Approved" : "Rejected";
            request.RejectReason = dto.Approved ? null : (dto.RejectReason ?? "Giấy tờ chưa hợp lệ hoặc mờ");
            request.ReviewedAt = DateTime.UtcNow;

            if (dto.Approved && isPropertyRequest && request.RoomId.HasValue)
            {
                var room = await _db.Rooms.FindAsync(request.RoomId.Value);
                if (room != null)
                {
                    room.IsPropertyVerified = true;
                    room.PropertyVerifiedAt = DateTime.UtcNow;
                }
            }
        }

        var landlordId = landlord?.Id ?? request!.UserId;
        var docLabel = isPropertyRequest ? "chủ quyền bất động sản" : "danh tính";

        _db.Notifications.Add(new Notification
        {
            Id = Guid.NewGuid(),
            UserId = landlordId,
            Title = dto.Approved ? $"Xác minh {docLabel} thành công" : $"Yêu cầu xác minh {docLabel} bị từ chối",
            Message = dto.Approved
                ? $"Hồ sơ xác minh ({request?.DocumentType ?? "CCCD"}) của bạn đã được phê duyệt thành công."
                : $"Hồ sơ xác minh ({request?.DocumentType ?? "CCCD"}) bị từ chối với lý do: {dto.RejectReason ?? "Thông tin không khớp hoặc ảnh không rõ"}. Vui lòng cập nhật lại.",
            Type = "Verification",
            LinkUrl = "/landlord/verify",
            CreatedAt = DateTime.UtcNow
        });

        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            Action = dto.Approved ? "ApproveVerification" : "RejectVerification",
            EntityType = "VerificationRequest",
            EntityId = (request?.Id ?? id).ToString(),
            Details = $"Duyệt xác minh ({request?.DocumentType ?? "CCCD"}) cho tài khoản {landlord?.Email ?? landlordId.ToString()}. Kết quả: {(dto.Approved ? "Chấp thuận" : "Từ chối")}",
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync();

        if (dto.Approved && isPropertyRequest && request?.RoomId.HasValue == true)
        {
            _memoryCache?.Remove($"trust_score:{request.RoomId.Value}");
            _memoryCache?.Remove($"room:detail:{request.RoomId.Value}");
            _memoryCache?.Remove($"room_detail:{request.RoomId.Value}");
            if (_cache != null)
            {
                try
                {
                    await _cache.SetStringAsync("rooms_cache_version", Guid.NewGuid().ToString("N"));
                    await _cache.RemoveAsync($"room:detail:{request.RoomId.Value}");
                    await _cache.RemoveAsync($"room_detail:{request.RoomId.Value}");
                }
                catch { }
            }
        }

        return ServiceResult<object>.Ok(new { message = dto.Approved ? "Đã duyệt hồ sơ xác minh thành công." : "Đã từ chối hồ sơ xác minh." });
    }

    public async Task<ServiceResult<object>> GetRoomsForModerationAsync()
    {
        var rooms = await _db.Rooms
            .Include(r => r.Landlord)
            .Include(r => r.Images)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new
            {
                r.Id,
                r.Title,
                r.Description,
                r.Address,
                r.Price,
                r.Area,
                r.RoomType,
                r.Utilities,
                r.Virtual3DUrl,
                LandlordName = r.Landlord.FullName,
                LandlordPhone = r.Landlord.PhoneNumber,
                LandlordEmail = r.Landlord.Email,
                LandlordAvatarUrl = r.Landlord.AvatarUrl,
                IsVerifiedLandlord = r.Landlord.IsVerified,
                r.Status,
                r.CreatedAt,
                Images = r.Images.Select(img => new { img.Id, img.ImageUrl, img.IsPrimary }).ToList()
            })
            .ToListAsync();

        return ServiceResult<object>.Ok(rooms);
    }

    public async Task<ServiceResult<object>> UpdateRoomStatusAsync(Guid roomId, RoomStatus status)
    {
        var room = await _db.Rooms.Include(r => r.Landlord).FirstOrDefaultAsync(r => r.Id == roomId);
        if (room == null) return ServiceResult<object>.NotFound("Không tìm thấy phòng trọ.");

        bool isValidTransition = (room.Status, status) switch
        {
            (RoomStatus.PendingApproval, RoomStatus.Available) => true,
            (RoomStatus.PendingApproval, RoomStatus.Hidden) => true,
            (RoomStatus.Available, RoomStatus.Rented) => true,
            (RoomStatus.Available, RoomStatus.Hidden) => true,
            (RoomStatus.Rented, RoomStatus.Available) => true,
            (RoomStatus.Rented, RoomStatus.Hidden) => true,
            (RoomStatus.Hidden, RoomStatus.Available) => true,
            (RoomStatus.Hidden, RoomStatus.PendingApproval) => true,
            var (from, to) when from == to => true,
            _ => false
        };

        if (!isValidTransition)
        {
            return ServiceResult<object>.Fail($"Không thể chuyển đổi trạng thái phòng từ '{room.Status}' sang '{status}'.", 400);
        }

        var oldStatus = room.Status;
        room.Status = status;

        Guid notifId = Guid.NewGuid();
        string notifTitle = status == RoomStatus.Available 
            ? "Tin đăng phòng đã được phê duyệt" 
            : (status == RoomStatus.Hidden ? "Phòng trọ đã bị ẩn bởi Quản trị viên" : "Cập nhật trạng thái tin đăng");
        string notifMessage = status == RoomStatus.Hidden ? $"Quản trị viên đã ẩn bài đăng phòng '{room.Title}' của bạn trên hệ thống." : $"Tin đăng '{room.Title}' đã được quản trị viên duyệt thành trạng thái: {status}.";

        if (oldStatus != status)
        {
            _db.Notifications.Add(new Notification
            {
                Id = notifId,
                UserId = room.LandlordId,
                Title = notifTitle,
                Message = notifMessage,
                Type = "Room",
                LinkUrl = $"/rooms/{room.Id}",
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync();

        if (_cache != null && oldStatus != status)
        {
            try
            {
                await _cache.SetStringAsync("rooms_cache_version", Guid.NewGuid().ToString("N"));
                await _cache.RemoveAsync($"room:detail:{roomId}");
                await _cache.RemoveAsync($"room_detail:{roomId}");
                _memoryCache?.Remove($"room:detail:{roomId}");
                _memoryCache?.Remove($"room_detail:{roomId}");
                await _cache.RemoveAsync("featured_rooms_6");
                await _cache.RemoveAsync("featured_rooms_8");
                await _cache.RemoveAsync("featured_rooms_10");
                await _cache.RemoveAsync("featured_rooms_12");
            }
            catch { }
        }

        var payload = new
        {
            roomId = room.Id.ToString(),
            title = room.Title,
            landlordId = room.LandlordId.ToString(),
            landlordName = room.Landlord?.FullName ?? "Chủ trọ",
            oldStatus = (int)oldStatus,
            newStatus = (int)status,
            statusName = status.ToString(),
            updatedAt = DateTime.UtcNow.ToString("o")
        };

        // Stream event to Kafka for decoupled processing/audit
        if (_kafkaProducer != null && oldStatus != status)
        {
            await _kafkaProducer.PublishNotificationAsync(new NotificationEvent
            {
                Id = notifId,
                EventType = "RoomStatusUpdated",
                UserId = room.LandlordId,
                Title = notifTitle,
                Message = notifMessage,
                Type = "Room",
                LinkUrl = $"/rooms/{room.Id}",
                CreatedAt = DateTime.UtcNow,
                Metadata = new Dictionary<string, object?>
                {
                    ["roomId"] = payload.roomId,
                    ["title"] = payload.title,
                    ["landlordId"] = payload.landlordId,
                    ["landlordName"] = payload.landlordName,
                    ["oldStatus"] = payload.oldStatus,
                    ["newStatus"] = payload.newStatus,
                    ["statusName"] = payload.statusName,
                    ["updatedAt"] = payload.updatedAt
                }
            });
        }

        // Direct SignalR broadcast fallback for instant UI response
        try
        {
            await _hubContext.Clients.Group(room.LandlordId.ToString().ToLower())
                .SendAsync("RoomStatusUpdated", payload);

            await _hubContext.Clients.Group("admins")
                .SendAsync("RoomModerated", payload);

            await _hubContext.Clients.All
                .SendAsync("RoomStatusChanged", payload);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SignalR Admin Room Approval Notice]: {ex.Message}");
        }

        return ServiceResult<object>.Ok(new { message = $"Đã cập nhật trạng thái phòng thành: {status}" });
    }

    public async Task<ServiceResult<object>> GetReportsAsync()
    {
        var reports = await _db.RoomReports
            .Include(r => r.Room)
            .Include(r => r.Reporter)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new
            {
                r.Id,
                r.RoomId,
                RoomTitle = r.Room.Title,
                r.ReporterId,
                ReporterName = r.Reporter.FullName,
                ReporterEmail = r.Reporter.Email,
                r.Reason,
                r.Details,
                r.Status,
                r.CreatedAt
            })
            .ToListAsync();

        return ServiceResult<object>.Ok(reports);
    }

    public async Task<ServiceResult<object>> UpdateReportStatusAsync(Guid reportId, string status)
    {
        var report = await _db.RoomReports.FindAsync(reportId);
        if (report == null) return ServiceResult<object>.NotFound("Không tìm thấy báo cáo.");

        report.Status = status;
        await _db.SaveChangesAsync();

        return ServiceResult<object>.Ok(new { message = $"Đã cập nhật trạng thái báo cáo thành: {status}" });
    }

    public async Task<ServiceResult<object>> GetRoommatePostsForModerationAsync()
    {
        var posts = await _db.RoommatePosts
            .Include(r => r.Customer)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new
            {
                r.Id,
                r.Title,
                r.Description,
                r.Budget,
                r.Location,
                r.MoveInDate,
                r.GenderPreference,
                r.LifestyleTraits,
                r.IsActive,
                r.CreatedAt,
                CustomerId = r.CustomerId,
                CustomerName = r.Customer.FullName,
                CustomerEmail = r.Customer.Email
            })
            .ToListAsync();

        return ServiceResult<object>.Ok(posts);
    }

    public async Task<ServiceResult<object>> UpdateRoommatePostStatusAsync(Guid id, bool isActive)
    {
        var post = await _db.RoommatePosts.FindAsync(id);
        if (post == null) return ServiceResult<object>.NotFound("Không tìm thấy bài đăng ở ghép.");

        post.IsActive = isActive;
        await _db.SaveChangesAsync();

        return ServiceResult<object>.Ok(new { message = isActive ? "Đã hiển thị lại bài đăng." : "Đã ẩn bài đăng vi phạm." });
    }

    public async Task<ServiceResult<List<PaymentTransactionDto>>> GetTransactionsAsync()
    {
        var transactions = await _db.PaymentTransactions
            .AsNoTracking()
            .Include(t => t.User)
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new PaymentTransactionDto
            {
                Id = t.Id,
                UserId = t.UserId,
                UserEmail = t.User != null ? t.User.Email : null,
                UserFullName = t.User != null ? t.User.FullName : null,
                SubscriptionId = t.SubscriptionId,
                Amount = t.Amount,
                PaymentMethod = t.PaymentMethod,
                TransactionRef = t.TransactionRef,
                Description = t.Description,
                Status = t.Status,
                CreatedAt = t.CreatedAt,
                CompletedAt = t.CompletedAt
            })
            .ToListAsync();

        return ServiceResult<List<PaymentTransactionDto>>.Ok(transactions);
    }
}
