using MediatR;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetSessionImage;

public sealed record GetSessionImageQuery(
    Guid SessionId,
    string ImageType) : IRequest<StoredSessionImage>;

public class GetSessionImageQueryHandler : IRequestHandler<GetSessionImageQuery, StoredSessionImage>
{
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly ISessionImageStorage _imageStorage;

    public GetSessionImageQueryHandler(
        IParkingSessionRepository sessionRepository,
        ISessionImageStorage imageStorage)
    {
        _sessionRepository = sessionRepository;
        _imageStorage = imageStorage;
    }

    public async Task<StoredSessionImage> Handle(GetSessionImageQuery request, CancellationToken cancellationToken)
    {
        var session = await _sessionRepository.GetByIdAsync(request.SessionId, cancellationToken)
            ?? throw new NotFoundException($"Không tìm thấy phiên đỗ xe '{request.SessionId}'.");

        var objectPath = request.ImageType.Trim().ToLowerInvariant() switch
        {
            "entry-full" => session.EntryFullImagePath,
            "entry-plate" => session.EntryCroppedPlatePath ?? session.EntryFullImagePath,
            "exit-full" => session.ExitFullImagePath,
            "exit-plate" => session.ExitCroppedPlatePath ?? session.ExitFullImagePath,
            _ => throw new BadRequestException($"Loại ảnh '{request.ImageType}' không hợp lệ.")
        };

        if (string.IsNullOrWhiteSpace(objectPath))
        {
            throw new NotFoundException("Ảnh không tồn tại cho phiên đỗ xe này.");
        }

        var image = await _imageStorage.DownloadAsync(objectPath, cancellationToken);
        if (image == null)
        {
            throw new NotFoundException("Không tìm thấy tệp ảnh trong kho lưu trữ.");
        }

        return image;
    }
}
