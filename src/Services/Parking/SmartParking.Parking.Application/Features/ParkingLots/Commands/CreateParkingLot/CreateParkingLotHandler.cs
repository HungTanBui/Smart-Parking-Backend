using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Text;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingLots.Commands.CreateParkingLot;

public class CreateParkingLotHandler : IRequestHandler<CreateParkingLotCommand, ParkingLotDto>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly ILotPricingRepository _pricingRepository;
    private readonly IUnitOfWork _unitOfWork;

    public CreateParkingLotHandler(IParkingLotRepository lotRepository, ILotPricingRepository pricingRepository, IUnitOfWork unitOfWork)
    {
        _lotRepository = lotRepository;
        _pricingRepository = pricingRepository;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Creates a new parking lot with its initial default pricing policy.
    /// </summary>
    /// <param name="request">Parking lot creation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created parking lot DTO.</returns>
    public async Task<ParkingLotDto> Handle(CreateParkingLotCommand request, CancellationToken cancellationToken)
    {
        var initialStatus = ParkingLotStatus.Closed;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (!ParkingLotFieldParser.TryParseStatus(request.Status, out var parsedStatus))
            {
                throw new BusinessRuleException(ParkingLotMessages.StatusInvalid, ErrorCodes.CODE_VALIDATION_FAILED);
            }

            if (parsedStatus == ParkingLotStatus.Open)
            {
                throw new BusinessRuleException(
                    ErrorCodes.MSG_LOT_PENALTY_SLOT_REQUIRED_TO_OPEN,
                    ErrorCodes.CODE_LOT_PENALTY_SLOT_REQUIRED);
            }

            initialStatus = parsedStatus;
        }

        var details = ParkingLotInputMapper.ToDetails(request);

        if (await _lotRepository.ActiveNameAddressExistsAsync(details.Name, details.Address, null, cancellationToken))
        {
            throw new ConflictException(ErrorCodes.MSG_NAME_ADDRESS_EXISTS);
        }

        var code = await ResolveCodeAsync(request.Code, details.Name, cancellationToken);

        var lot = ParkingLot.Create(code, details, request.AdminId, managerId: request.ManagerId, initialStatus: initialStatus);
        await _lotRepository.AddAsync(lot, cancellationToken);

        // Every lot starts with the default tariff of SRS 3.5.1 (version 1)
        await _pricingRepository.AddAsync(LotPricingPolicy.CreateDefault(lot.Id, lot.CreatedAt, request.AdminId), cancellationToken);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // Another request took the same code between the check and the insert
            throw new ConflictException(ErrorCodes.MSG_CODE_EXISTS);
        }

        return ParkingLotDto.From(lot, counts: null, includeAudit: true);
    }

    /// <summary>
    /// Resolves and validates the explicit lot code or generates a unique slug from the lot name.
    /// </summary>
    /// <param name="requestedCode">Optional caller-supplied lot code.</param>
    /// <param name="name">Parking lot name used for slugification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Unique normalized parking lot code.</returns>
    private async Task<string> ResolveCodeAsync(string? requestedCode, string name, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(requestedCode))
        {
            var code = requestedCode.Trim().ToLowerInvariant();
            if (await _lotRepository.CodeExistsAsync(code, cancellationToken))
            {
                throw new ConflictException(ErrorCodes.MSG_CODE_EXISTS);
            }

            return code;
        }

        // No code given: build one from the name and add "-2", "-3"... when it is taken
        var baseCode = TextNormalizer.Slugify(name);
        var taken = (await _lotRepository.GetCodesWithPrefixAsync(baseCode, cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!taken.Contains(baseCode))
        {
            return baseCode;
        }

        for (var n = 2; ; n++)
        {
            var suffix = $"-{n}";
            var stem = baseCode.Length + suffix.Length > TextNormalizer.MaxCodeLength
                ? baseCode[..(TextNormalizer.MaxCodeLength - suffix.Length)].TrimEnd('-')
                : baseCode;
            var candidate = stem + suffix;

            if (!taken.Contains(candidate) &&
                (stem == baseCode || !await _lotRepository.CodeExistsAsync(candidate, cancellationToken)))
            {
                return candidate;
            }
        }
    }
}
