using MediatR;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceByPaymentId;

/// <summary>
/// Handler for retrieving a VAT invoice by PaymentId.
/// </summary>
public class GetVatInvoiceByPaymentIdHandler : IRequestHandler<GetVatInvoiceByPaymentIdQuery, VatInvoiceDto?>
{
    private readonly IVatInvoiceRepository _vatInvoiceRepository;

    public GetVatInvoiceByPaymentIdHandler(IVatInvoiceRepository vatInvoiceRepository)
    {
        _vatInvoiceRepository = vatInvoiceRepository;
    }

    public async Task<VatInvoiceDto?> Handle(GetVatInvoiceByPaymentIdQuery request, CancellationToken cancellationToken)
    {
        var invoice = await _vatInvoiceRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        return invoice == null ? null : VatInvoiceDto.FromEntity(invoice);
    }
}

