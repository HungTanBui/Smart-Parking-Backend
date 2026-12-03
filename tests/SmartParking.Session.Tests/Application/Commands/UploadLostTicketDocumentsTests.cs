using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.UploadLostTicketDocuments;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Infrastructure.Security;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>Verifies upload validation, sanitization, and encryption of lost-ticket photos.</summary>
public sealed class UploadLostTicketDocumentsTests
{
    private readonly Mock<ILostTicketDocumentRepository> _documents = new();
    private readonly Mock<ILostTicketDocumentStorage> _storage = new();
    private readonly Mock<IUnitOfWork> _unit = new();
    private readonly AesGcmLostTicketDocumentProtector _protector;
    private readonly List<byte[]> _stored = [];
    private readonly Guid _sessionId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();

    /// <summary>Creates a test handler with an in-memory generated AES key.</summary>
    public UploadLostTicketDocumentsTests()
    {
        var key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["LostTicketDocuments:ActiveKeyId"] = "test-key",
            ["LostTicketDocuments:Keys:test-key"] = Convert.ToBase64String(key)
        }).Build();
        _protector = new AesGcmLostTicketDocumentProtector(configuration);
        _documents.Setup(x => x.IsSessionActiveAsync(_sessionId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _storage.Setup(x => x.UploadAsync(_sessionId, It.IsAny<Guid>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, Guid, byte[], CancellationToken>((_, _, bytes, _) => _stored.Add(bytes.ToArray()))
            .ReturnsAsync((Guid session, Guid id, byte[] _, CancellationToken _) => $"lost-ticket-documents/{session:N}/{id:N}.bin");
    }

    /// <summary>Builds a handler with the configured mocks.</summary>
    /// <returns>A command handler.</returns>
    private UploadLostTicketDocumentsCommandHandler Handler() => new(_documents.Object, _storage.Object, _protector,
        _unit.Object, NullLogger<UploadLostTicketDocumentsCommandHandler>.Instance);

    /// <summary>Creates a valid minimal JPEG marker stream.</summary>
    /// <returns>JPEG bytes.</returns>
    private static byte[] Jpeg() => [0xff, 0xd8, 0xff, 0xda, 0, 2, 0x11, 0x22, 0xff, 0xd9];

    /// <summary>Rejects executable bytes even when the submitted file name might claim an image extension.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_WithNonImageMagicBytes_IsRejected()
    {
        var act = () => Handler().Handle(new(_sessionId, ["MZ executable"u8.ToArray()], _userId, "Staff", 30), default);
        await act.Should().ThrowAsync<BadRequestException>();
        _storage.Verify(x => x.UploadAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>Enforces the file count and per-file size limits.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_EnforcesFileCountAndFiveMegabyteLimit()
    {
        var empty = () => Handler().Handle(new(_sessionId, [], _userId, "Staff", 30), default);
        var four = () => Handler().Handle(new(_sessionId, [Jpeg(), Jpeg(), Jpeg(), Jpeg()], _userId, "Staff", 30), default);
        var oversized = () => Handler().Handle(new(_sessionId, [new byte[5 * 1024 * 1024 + 1]], _userId, "Staff", 30), default);
        await empty.Should().ThrowAsync<BadRequestException>();
        await four.Should().ThrowAsync<BadRequestException>();
        await oversized.Should().ThrowAsync<BadRequestException>();
    }

    /// <summary>Rejects photo upload when its session is closed.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_WhenSessionIsInactive_IsRejected()
    {
        _documents.Setup(x => x.IsSessionActiveAsync(_sessionId, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var act = () => Handler().Handle(new(_sessionId, [Jpeg()], _userId, "Staff", 30), default);
        await act.Should().ThrowAsync<BadRequestException>();
        _storage.Verify(x => x.UploadAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>Stores ciphertext instead of the uploaded image bytes.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_StoresEncryptedBytes()
    {
        var jpeg = Jpeg();
        await Handler().Handle(new(_sessionId, [jpeg], _userId, "Staff", 30), default);
        _stored.Should().ContainSingle();
        _stored[0].Should().NotEqual(jpeg);
        _protector.Decrypt(_stored[0], _protector.ActiveKeyId).Should().Equal(jpeg);
    }

    /// <summary>Removes JPEG APP1 metadata before encryption and storage.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_WithJpegApp1Metadata_StripsItBeforeEncryption()
    {
        byte[] jpegWithApp1 = [0xff, 0xd8, 0xff, 0xe1, 0, 6, 0x45, 0x58, 0x49, 0x46, 0xff, 0xda, 0, 2, 0x11, 0xff, 0xd9];
        await Handler().Handle(new(_sessionId, [jpegWithApp1], _userId, "Staff", 30), default);
        var decrypted = _protector.Decrypt(_stored.Single(), _protector.ActiveKeyId);
        decrypted.Should().NotContain(new byte[] { 0x45, 0x58, 0x49, 0x46 });
        decrypted.Should().StartWith(new byte[] { 0xff, 0xd8 });
    }

    /// <summary>Saves the document rows only after every image has been stored.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_WhenEveryFileSucceeds_SavesRowsOnce()
    {
        await Handler().Handle(new(_sessionId, [Jpeg(), Jpeg()], _userId, "Staff", 30), default);

        _unit.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _documents.Verify(x => x.AddAsync(It.IsAny<LostTicketDocument>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        _storage.Verify(x => x.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>Removes objects already stored when a later file fails, and saves no rows.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_WhenSecondFileFails_DeletesFirstObjectAndSavesNothing()
    {
        var firstPath = $"lost-ticket-documents/{_sessionId:N}/first.bin";
        _storage.SetupSequence(x => x.UploadAsync(_sessionId, It.IsAny<Guid>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(firstPath)
            .ThrowsAsync(new ServiceUnavailableException("Không lưu được ảnh giấy tờ, vui lòng thử lại hoặc báo quản trị."));

        var act = () => Handler().Handle(new(_sessionId, [Jpeg(), Jpeg()], _userId, "Staff", 30), default);

        await act.Should().ThrowAsync<ServiceUnavailableException>();
        _storage.Verify(x => x.DeleteAsync(firstPath, It.IsAny<CancellationToken>()), Times.Once);
        _unit.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        _documents.Verify(x => x.AddAsync(It.IsAny<LostTicketDocument>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>Still surfaces the original upload error when removing the partial object also fails.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_WhenCleanupFails_StillThrowsTheUploadError()
    {
        _storage.SetupSequence(x => x.UploadAsync(_sessionId, It.IsAny<Guid>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("first.bin")
            .ThrowsAsync(new ServiceUnavailableException("upload failed"));
        _storage.Setup(x => x.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException("delete failed"));

        var act = () => Handler().Handle(new(_sessionId, [Jpeg(), Jpeg()], _userId, "Staff", 30), default);

        (await act.Should().ThrowAsync<ServiceUnavailableException>()).WithMessage("upload failed");
        _unit.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
