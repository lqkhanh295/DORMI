using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dormi.Application.Common;
using Dormi.Application.DTOs;

namespace Dormi.Application.Interfaces;

public interface ILandlordDashboardService
{
    Task<ServiceResult<LandlordAnalyticsDto>> GetAnalyticsAsync(Guid landlordId, bool refresh = false);
    Task<ServiceResult<RealLeadAnalyticsDto>> GetLeadAnalyticsAsync(Guid landlordId, Guid? roomId, bool refresh = false);
    Task<ServiceResult<List<PaymentTransactionDto>>> GetBillingHistoryAsync(Guid landlordId);
    Task<ServiceResult<object>> CheckoutSubscriptionAsync(Guid landlordId, CheckoutDto dto, string clientIp);
    Task<ServiceResult<object>> GetPaymentStatusAsync(Guid landlordId, string transactionRef);
    Task<ServiceResult<object>> SimulateGatewayPaymentAsync(Guid landlordId, PaymentVerifyDto dto);
    Task<ServiceResult<object>> VerifyPaymentAsync(Guid landlordId, PaymentVerifyDto dto);
    Task<ServiceResult<string>> ProcessVnpayReturnAsync(IDictionary<string, string> queryParams, string vnp_TxnRef, string vnp_ResponseCode, string vnp_SecureHash);
    Task<ServiceResult<object>> ProcessPayOSWebhookAsync(PayOS.Models.Webhooks.Webhook webhook);
    Task<ServiceResult<string>> ConfirmPayOSWebhookUrlAsync(string webhookUrl);
    Task<ServiceResult<List<TenantDiscoveryDto>>> DiscoverTenantsAsync(Guid landlordId);
    Task<ServiceResult<object>> BoostRoomAsync(Guid landlordId, Guid roomId, BoostRoomDto dto, string clientIp);
    Task<ServiceResult<object>> InviteTenantToRoomAsync(Guid landlordId, InviteTenantDto dto);
}
