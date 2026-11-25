using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace SmartParking.Identity.API.DTOs;

[ModelBinder(BinderType = typeof(FlexibleUpdateProfileBinder))]
public record UpdateProfileRequest(
    string? FullName,
    string? PhoneNumber,
    [property: JsonConverter(typeof(FlexibleBlobJsonConverter))]
    byte[]? AvatarData,
    bool RemoveAvatar = false,
    string? AvatarUrl = null
);

public record ChangePasswordRequest(
    string OldPassword,
    string NewPassword
);

public record UpdateStaffProfileRequest(
    string? FullName,
    string? PhoneNumber,
    string? Email
);

/// <summary>
/// Custom Model Binder that allows PATCH /api/user/profile to accept BOTH:
/// 1. multipart/form-data (FormData with binary Blob / File or string fields)
/// 2. application/json (JSON body with Base64 string, Data URL, or byte array)
/// Prevents HTTP 415 Unsupported Media Type errors across all clients.
/// </summary>
public class FlexibleUpdateProfileBinder : IModelBinder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var request = bindingContext.HttpContext.Request;

        // Case 1: Client sends multipart/form-data or application/x-www-form-urlencoded (e.g. FormData with Blob/File)
        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(bindingContext.HttpContext.RequestAborted);

            var fullName = form["fullName"].FirstOrDefault();
            var phoneNumber = form["phoneNumber"].FirstOrDefault();
            var removeAvatarStr = form["removeAvatar"].FirstOrDefault();
            var removeAvatar = bool.TryParse(removeAvatarStr, out var parsedRemove) && parsedRemove;
            var avatarUrl = form["avatarUrl"].FirstOrDefault();
            byte[]? avatarBytes = null;

            // Check if avatarData was uploaded as a binary File / Blob in FormData
            var file = form.Files.GetFile("avatarData") ?? form.Files.FirstOrDefault();
            if (file != null && file.Length > 0)
            {
                using var ms = new MemoryStream();
                await file.CopyToAsync(ms, bindingContext.HttpContext.RequestAborted);
                avatarBytes = ms.ToArray();
            }
            else
            {
                // Or if avatarData was passed as a Base64/DataURL text field inside FormData
                var avatarStr = form["avatarData"].FirstOrDefault();
                avatarBytes = FlexibleBlobJsonConverter.ParseBase64OrDataUrl(avatarStr);
            }

            bindingContext.Result = ModelBindingResult.Success(
                new UpdateProfileRequest(fullName, phoneNumber, avatarBytes, removeAvatar, avatarUrl));
            return;
        }

        // Case 2: Client sends application/json (or raw JSON body)
        try
        {
            var model = await JsonSerializer.DeserializeAsync<UpdateProfileRequest>(
                request.Body,
                JsonOptions,
                bindingContext.HttpContext.RequestAborted);

            bindingContext.Result = ModelBindingResult.Success(
                model ?? new UpdateProfileRequest(null, null, null, false));
        }
        catch (JsonException ex)
        {
            bindingContext.ModelState.AddModelError("avatarData", ex.Message);
            bindingContext.Result = ModelBindingResult.Failed();
        }
    }
}

/// <summary>
/// Custom JSON converter for blob (byte[]) fields that supports:
/// - Raw Base64 string ("iVBORw0KGgo...")
/// - Data URL format ("data:image/png;base64,iVBORw0KGgo...")
/// - JSON numeric byte array ([137, 80, 78, 71, ...])
/// - Null / empty string / Swagger placeholder ("string")
/// </summary>
public class FlexibleBlobJsonConverter : JsonConverter<byte[]?>
{
    public override byte[]? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var str = reader.GetString();
            try
            {
                return ParseBase64OrDataUrl(str);
            }
            catch (FormatException ex)
            {
                throw new JsonException(SmartParking.Identity.Application.Common.Constants.UserMessages.InvalidAvatarData, ex);
            }
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var bytes = new List<byte>();
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndArray)
                {
                    return bytes.ToArray();
                }

                if (reader.TokenType == JsonTokenType.Number && reader.TryGetByte(out var b))
                {
                    bytes.Add(b);
                }
                else
                {
                    throw new JsonException(SmartParking.Identity.Application.Common.Constants.UserMessages.InvalidAvatarData);
                }
            }
        }

        throw new JsonException(SmartParking.Identity.Application.Common.Constants.UserMessages.InvalidAvatarData);
    }

    public override void Write(Utf8JsonWriter writer, byte[]? value, JsonSerializerOptions options)
    {
        if (value == null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteBase64StringValue(value);
    }

    public static byte[]? ParseBase64OrDataUrl(string? str)
    {
        str = str?.Trim();
        if (string.IsNullOrEmpty(str) || str.Equals("string", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var base64Index = str.IndexOf(";base64,", StringComparison.OrdinalIgnoreCase);
        if (base64Index >= 0)
        {
            str = str[(base64Index + ";base64,".Length)..];
        }

        return Convert.FromBase64String(str);
    }
}

public record LinkVneidRequest(
    string Code,
    string CodeVerifier,
    string RedirectUri,
    string Nonce
);
