using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayOS;
using PayOS.Models.V2.PaymentRequests;
using PayOS.Models.Webhooks;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Infrastructure.Configuration;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// PayOS payment gateway service implementing IPayosService.
/// Encapsulates direct interaction with the Net.payOS SDK client.
/// </summary>
public class PayosService : IPayosService
{
    private readonly PayOSClient _client;
    private readonly PayosSettings _settings;
    private readonly ILogger<PayosService> _logger;

    /// <summary>
    /// Initializes a new instance of PayosService with configured credentials.
    /// </summary>
    /// <param name="options">PayOS settings.</param>
    /// <param name="logger">Logger instance.</param>
    public PayosService(
        IOptions<PayosSettings> options,
        ILogger<PayosService> logger)
    {
        _settings = options.Value;
        _logger = logger;

        _client = new PayOSClient(
            clientId: _settings.ClientId,
            apiKey: _settings.ApiKey,
            checksumKey: _settings.ChecksumKey);
    }

    /// <inheritdoc />
    public async Task<CreatePayosLinkResult> CreatePaymentLinkAsync(
        CreatePayosLinkRequest request,
        CancellationToken cancellationToken = default)
    {
        var returnUrl = string.IsNullOrWhiteSpace(request.ReturnUrl) ? _settings.ReturnUrl : request.ReturnUrl;
        var cancelUrl = string.IsNullOrWhiteSpace(request.CancelUrl) ? _settings.CancelUrl : request.CancelUrl;

        var items = new List<PaymentLinkItem>
        {
            new()
            {
                Name = request.Description,
                Quantity = 1,
                Price = request.Amount
            }
        };

        var payosRequest = new CreatePaymentLinkRequest
        {
            OrderCode = request.OrderCode,
            Amount = request.Amount,
            Description = request.Description,
            Items = items,
            ReturnUrl = returnUrl,
            CancelUrl = cancelUrl,
            BuyerName = request.BuyerName,
            BuyerEmail = request.BuyerEmail,
            BuyerPhone = request.BuyerPhone
        };

        _logger.LogInformation("Creating PayOS payment link for orderCode: {OrderCode}, amount: {Amount}", request.OrderCode, request.Amount);

        var result = await _client.PaymentRequests.CreateAsync(payosRequest);

        return new CreatePayosLinkResult(
            Bin: result.Bin ?? string.Empty,
            AccountNumber: result.AccountNumber ?? string.Empty,
            AccountName: result.AccountName ?? string.Empty,
            Amount: (int)result.Amount,
            Description: result.Description ?? string.Empty,
            OrderCode: result.OrderCode,
            Currency: result.Currency ?? "VND",
            PaymentLinkId: result.PaymentLinkId ?? string.Empty,
            Status: result.Status.ToString(),
            CheckoutUrl: result.CheckoutUrl ?? string.Empty,
            QrCode: result.QrCode ?? string.Empty);
    }

    /// <inheritdoc />
    public async Task<PayosWebhookData> VerifyWebhookDataAsync(
        PayosWebhookPayload payload,
        CancellationToken cancellationToken = default)
    {
        var webhook = new Webhook
        {
            Code = payload.Code,
            Signature = payload.Signature,
            Data = payload.Data != null
                ? new WebhookData
                {
                    OrderCode = payload.Data.OrderCode,
                    Amount = payload.Data.Amount,
                    Description = payload.Data.Description ?? string.Empty,
                    AccountNumber = payload.Data.AccountNumber ?? string.Empty,
                    Reference = payload.Data.Reference ?? string.Empty,
                    TransactionDateTime = payload.Data.TransactionDateTime ?? string.Empty,
                    Currency = payload.Data.Currency ?? "VND",
                    PaymentLinkId = payload.Data.PaymentLinkId ?? string.Empty,
                    Code = payload.Data.Code ?? string.Empty
                }
                : new WebhookData()
        };

        var verified = await _client.Webhooks.VerifyAsync(webhook);

        return new PayosWebhookData(
            OrderCode: verified.OrderCode,
            Amount: (int)verified.Amount,
            Description: verified.Description ?? string.Empty,
            AccountNumber: verified.AccountNumber,
            Reference: verified.Reference,
            TransactionDateTime: verified.TransactionDateTime,
            Currency: verified.Currency,
            PaymentLinkId: verified.PaymentLinkId,
            Code: verified.Code,
            Desc: verified.Description);
    }

    /// <inheritdoc />
    public async Task<PayosPaymentLinkInfo> GetPaymentLinkInformationAsync(
        long orderCode,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Retrieving PayOS payment link information for orderCode: {OrderCode}", orderCode);

        var info = await _client.PaymentRequests.GetAsync(orderCode);

        return new PayosPaymentLinkInfo(
            Id: info.Id ?? string.Empty,
            OrderCode: info.OrderCode,
            Amount: (int)info.Amount,
            AmountPaid: (int)info.AmountPaid,
            AmountRemaining: (int)info.AmountRemaining,
            Status: info.Status.ToString(),
            CreatedAt: info.CreatedAt?.ToString(),
            CanceledAt: info.CanceledAt?.ToString(),
            CancellationReason: info.CancellationReason);
    }

    /// <inheritdoc />
    public async Task<PayosPaymentLinkInfo> CancelPaymentLinkAsync(
        long orderCode,
        string? cancellationReason = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Cancelling PayOS payment link for orderCode: {OrderCode}", orderCode);

        var info = await _client.PaymentRequests.CancelAsync(orderCode, cancellationReason);

        return new PayosPaymentLinkInfo(
            Id: info.Id ?? string.Empty,
            OrderCode: info.OrderCode,
            Amount: (int)info.Amount,
            AmountPaid: (int)info.AmountPaid,
            AmountRemaining: (int)info.AmountRemaining,
            Status: info.Status.ToString(),
            CreatedAt: info.CreatedAt?.ToString(),
            CanceledAt: info.CanceledAt?.ToString(),
            CancellationReason: info.CancellationReason);
    }
}
