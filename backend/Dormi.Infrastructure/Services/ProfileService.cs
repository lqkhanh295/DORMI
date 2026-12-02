using System;
using System.Linq;
using System.Threading.Tasks;
using Dormi.Application.Common;
using Dormi.Application.DTOs;
using Dormi.Application.Interfaces;
using Dormi.Domain.Entities;
using Dormi.Domain.Enums;
using Dormi.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Dormi.Infrastructure.Services;

public class ProfileService : IProfileService
{
    private readonly DormiDbContext _db;
    private readonly IMemoryCache? _memCache;

    public ProfileService(DormiDbContext db, IMemoryCache? memCache = null)
    {
        _db = db;
        _memCache = memCache;
    }

    public async Task<ServiceResult<CustomerProfileDto>> GetCustomerProfileAsync(Guid userId)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return ServiceResult<CustomerProfileDto>.NotFound("Không tìm thấy thông tin người dùng.");

        return ServiceResult<CustomerProfileDto>.Ok(new CustomerProfileDto
        {
            FullName = user.FullName,
            PhoneNumber = user.PhoneNumber,
            AvatarUrl = user.AvatarUrl,
            Preferences = user.Preferences,
            Lifestyle = user.Lifestyle,
            IsLookingForRoommate = user.IsLookingForRoommate
        });
    }

    public async Task<ServiceResult<object>> UpdateCustomerProfileAsync(Guid userId, CustomerProfileDto dto)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return ServiceResult<object>.NotFound("Không tìm thấy thông tin người dùng.");

        if (!string.IsNullOrWhiteSpace(dto.FullName)) user.FullName = dto.FullName.Trim();
        if (dto.PhoneNumber != null) user.PhoneNumber = dto.PhoneNumber.Trim();
        if (!string.IsNullOrWhiteSpace(dto.AvatarUrl))
        {
            user.AvatarUrl = dto.AvatarUrl.Length > 200000 
                ? "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=200&q=80" 
                : dto.AvatarUrl.Trim();
        }
        if (dto.Preferences != null) user.Preferences = dto.Preferences;
        if (dto.Lifestyle != null) user.Lifestyle = dto.Lifestyle;
        if (dto.IsLookingForRoommate.HasValue) user.IsLookingForRoommate = dto.IsLookingForRoommate.Value;

        await _db.SaveChangesAsync();
        _memCache?.Remove($"roommate_recs:{userId}");
        return ServiceResult<object>.Ok(new { message = "Cập nhật hồ sơ thành công.", fullName = user.FullName, avatarUrl = user.AvatarUrl });
    }

    public async Task<ServiceResult<LandlordProfileDto>> GetLandlordProfileAsync(Guid userId)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null || user.Role != UserRole.Landlord)
        {
            return ServiceResult<LandlordProfileDto>.NotFound("Không tìm thấy thông tin tài khoản Chủ trọ.");
        }

        return ServiceResult<LandlordProfileDto>.Ok(new LandlordProfileDto
        {
            FullName = user.FullName,
            IsVerified = user.IsVerified,
            PhoneNumber = user.PhoneNumber,
            AvatarUrl = user.AvatarUrl
        });
    }

    public async Task<ServiceResult<object>> UpdateLandlordProfileAsync(Guid userId, LandlordProfileDto dto)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null || user.Role != UserRole.Landlord)
        {
            return ServiceResult<object>.NotFound("Không tìm thấy thông tin tài khoản Chủ trọ.");
        }

        if (!string.IsNullOrWhiteSpace(dto.FullName)) user.FullName = dto.FullName.Trim();
        if (dto.PhoneNumber != null) user.PhoneNumber = dto.PhoneNumber.Trim();
        if (!string.IsNullOrWhiteSpace(dto.AvatarUrl))
        {
            user.AvatarUrl = dto.AvatarUrl.Length > 200000 
                ? "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=200&q=80" 
                : dto.AvatarUrl.Trim();
        }

        await _db.SaveChangesAsync();
        return ServiceResult<object>.Ok(new { message = "Cập nhật hồ sơ chủ trọ thành công.", fullName = user.FullName, avatarUrl = user.AvatarUrl });
    }

    public async Task<ServiceResult<object>> UpdateAvatarAsync(Guid userId, string avatarUrl)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return ServiceResult<object>.NotFound("Không tìm thấy thông tin người dùng.");

        user.AvatarUrl = (!string.IsNullOrWhiteSpace(avatarUrl) && avatarUrl.Length > 200000)
            ? "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=200&q=80"
            : avatarUrl.Trim();
        await _db.SaveChangesAsync();
        return ServiceResult<object>.Ok(new { message = "Cập nhật ảnh đại diện thành công.", avatarUrl = user.AvatarUrl });
    }

    public async Task<ServiceResult<object>> SubmitLandlordVerificationAsync(Guid userId, SubmitVerificationDto dto)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null || user.Role != UserRole.Landlord)
        {
            return ServiceResult<object>.Fail("Chỉ tài khoản Chủ trọ mới có thể gửi yêu cầu xác minh danh tính.", 400);
        }

        if (string.IsNullOrWhiteSpace(dto.DocumentNumber) || string.IsNullOrWhiteSpace(dto.FrontImageUrl) || string.IsNullOrWhiteSpace(dto.BackImageUrl))
        {
            return ServiceResult<object>.Fail("Vui lòng cung cấp đầy đủ Số CCCD/ĐKKD và hình ảnh 2 mặt của giấy tờ xác minh.", 400);
        }

        if (VerificationDocumentTypes.IsPropertyDocument(dto.DocumentType))
        {
            return ServiceResult<object>.Fail("Giấy tờ chủ quyền bất động sản vui lòng nộp tại mục xác minh Chủ quyền (Sổ đỏ).", 400);
        }

        var docType = string.IsNullOrWhiteSpace(dto.DocumentType) ? "CCCD" : dto.DocumentType.Trim();
        var docNumber = dto.DocumentNumber.Trim();
        if (string.Equals(docType, "CCCD", StringComparison.OrdinalIgnoreCase) &&
            (docNumber.Length != 12 || !docNumber.All(char.IsDigit)))
        {
            return ServiceResult<object>.Fail("Số CCCD phải gồm đúng 12 chữ số.", 400);
        }

        var existingRequest = await _db.VerificationRequests
            .Where(r => r.UserId == userId && !VerificationDocumentTypes.PropertyTypes.Contains(r.DocumentType))
            .OrderByDescending(r => r.SubmittedAt)
            .FirstOrDefaultAsync();

        if (existingRequest != null && existingRequest.Status == "Pending")
        {
            existingRequest.DocumentType = docType;
            existingRequest.DocumentNumber = docNumber;
            existingRequest.FrontImageUrl = dto.FrontImageUrl.Trim();
            existingRequest.BackImageUrl = dto.BackImageUrl.Trim();
            existingRequest.SubmittedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            return ServiceResult<object>.Ok(new { message = "Đã cập nhật hồ sơ xác minh đang chờ duyệt.", requestId = existingRequest.Id, status = "Pending" });
        }

        var newRequest = new VerificationRequest
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            DocumentType = docType,
            DocumentNumber = docNumber,
            FrontImageUrl = dto.FrontImageUrl.Trim(),
            BackImageUrl = dto.BackImageUrl.Trim(),
            Status = "Pending",
            SubmittedAt = DateTime.UtcNow
        };

        _db.VerificationRequests.Add(newRequest);
        await _db.SaveChangesAsync();

        return ServiceResult<object>.Ok(new { message = "Hồ sơ xác minh đã được gửi thành công. Ban quản trị sẽ đối soát và phê duyệt trong vòng 24 giờ.", requestId = newRequest.Id, status = "Pending" });
    }

    public async Task<ServiceResult<object>> GetLandlordVerificationAsync(Guid userId)
    {
        var identityRequest = await _db.VerificationRequests
            .Where(r => r.UserId == userId && !VerificationDocumentTypes.PropertyTypes.Contains(r.DocumentType))
            .OrderByDescending(r => r.SubmittedAt)
            .FirstOrDefaultAsync();

        var propertyRequests = await _db.VerificationRequests
            .Where(r => r.UserId == userId && VerificationDocumentTypes.PropertyTypes.Contains(r.DocumentType))
            .OrderByDescending(r => r.SubmittedAt)
            .Select(r => new
            {
                id = r.Id,
                roomId = r.RoomId,
                documentType = r.DocumentType,
                documentNumber = r.DocumentNumber,
                propertyAddress = r.PropertyAddress,
                status = r.Status,
                rejectReason = r.RejectReason,
                submittedAt = r.SubmittedAt,
                reviewedAt = r.ReviewedAt
            })
            .ToListAsync();

        var user = await _db.Users.FindAsync(userId);

        return ServiceResult<object>.Ok(new
        {
            isVerified = user?.IsVerified ?? false,
            hasSubmitted = identityRequest != null,
            status = identityRequest?.Status ?? (user?.IsVerified == true ? "Approved" : "NotSubmitted"),
            documentType = identityRequest?.DocumentType,
            documentNumber = identityRequest?.DocumentNumber,
            frontImageUrl = identityRequest?.FrontImageUrl,
            backImageUrl = identityRequest?.BackImageUrl,
            submittedAt = identityRequest?.SubmittedAt,
            reviewedAt = identityRequest?.ReviewedAt,
            rejectReason = identityRequest?.RejectReason,
            propertyRequests
        });
    }
}
