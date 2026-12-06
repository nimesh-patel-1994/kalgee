using Kalgee.Application.Common.Errors;
using Kalgee.Application.Files;

using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Kalgee.Api.Endpoints;

/// <summary>
/// Reads an upload of one <c>file</c> field by hand: the form is not bound, so the size limit applies while the body is read
/// (SEC-BE-013, SEC-BE-014).
/// </summary>
internal static class MultipartUpload
{
    /// <summary>Room for the multipart boundaries and headers around the file.</summary>
    public const int Overhead = 16 * 1024;

    /// <param name="request">The request.</param>
    /// <param name="maxFileBytes">A larger file is a 413.</param>
    /// <param name="textField">A short text field to read beside the file, or null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static async Task<(string? Text, string FileName, byte[] Content)> ReadAsync(
        HttpRequest request, int maxFileBytes, string? textField, CancellationToken cancellationToken)
    {
        if (request.ContentLength > maxFileBytes + Overhead)
        {
            throw new PayloadTooLargeException(maxFileBytes);
        }

        var boundary = MediaTypeHeaderValue.TryParse(request.ContentType, out var type) ? HeaderUtilities.RemoveQuotes(type.Boundary).Value : null;
        if (string.IsNullOrEmpty(boundary) || boundary.Length > 70)
        {
            throw new ValidationFailedException("file", "Send the file as multipart/form-data.");
        }

        string? text = null;
        string? fileName = null;
        byte[]? content = null;
        try
        {
            var reader = new MultipartReader(boundary, request.Body);
            while (await reader.ReadNextSectionAsync(cancellationToken) is { } section)
            {
                if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition))
                {
                    continue;
                }

                var field = HeaderUtilities.RemoveQuotes(disposition.Name).Value;
                if (field == textField && text is null)
                {
                    var buffer = new char[64];
                    using var value = new StreamReader(section.Body);
                    text = new string(buffer, 0, await value.ReadBlockAsync(buffer, cancellationToken));
                }
                else if (field == "file" && content is null)
                {
                    fileName = disposition.FileNameStar.HasValue ? disposition.FileNameStar.Value : HeaderUtilities.RemoveQuotes(disposition.FileName).Value;
                    content = await FileService.ReadWithinLimitAsync(section.Body, cancellationToken, maxFileBytes);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException && ex is not BadHttpRequestException)
        {
            throw new ValidationFailedException("file", "The multipart body could not be read.");
        }

        return content is null
            ? throw new ValidationFailedException("file", "A file is required.")
            : (text, fileName ?? string.Empty, content);
    }
}
