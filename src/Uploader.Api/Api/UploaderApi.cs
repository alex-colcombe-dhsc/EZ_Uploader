using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Uploader.Api.Options;
using Uploader.Api.Uploads;

namespace Uploader.Api.Api;

public static class AuthPolicies
{
    public const string ApiAccess = "ApiAccess";
}

public sealed record DestinationDto(string Id, string DisplayName, string? Description, IReadOnlyList<string> AllowedExtensions, int MaxSizeMb);

public static class UploaderApi
{
    /// <summary>Headroom for multipart boundaries and headers on top of the file itself.</summary>
    private const long MultipartOverheadBytes = 1024 * 1024;

    public static IEndpointRouteBuilder MapUploaderApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(AuthPolicies.ApiAccess);

        api.MapGet("/me", (ClaimsPrincipal principal) =>
        {
            var user = UploaderUser.From(principal);
            return Results.Ok(new { user.Name, Roles = user.Roles.Order().ToList() });
        });

        api.MapGet("/destinations", (ClaimsPrincipal principal, IOptions<UploaderOptions> options) =>
        {
            var user = UploaderUser.From(principal);
            var visible = options.Value.Destinations
                .Where(d => user.HasRole(d.RequiredRole))
                .Select(ToDto)
                .ToList();
            return Results.Ok(visible);
        });

        api.MapGet("/destinations/{id}/files", async (
            string id, ClaimsPrincipal principal, IOptions<UploaderOptions> options, UploadService uploads, CancellationToken ct) =>
        {
            if (Resolve(id, principal, options.Value, out var destination) is { } denied) return denied;
            var files = await uploads.ListRecentAsync(destination, ct);
            return Results.Ok(files);
        });

        api.MapPost("/destinations/{id}/uploads", Upload).DisableAntiforgery();

        return app;
    }

    private static async Task<IResult> Upload(
        string id, HttpContext context, IOptions<UploaderOptions> options, UploadService uploads, CancellationToken ct)
    {
        if (Resolve(id, context.User, options.Value, out var destination) is { } denied) return denied;

        var maxRequestBytes = destination.MaxBytes + MultipartOverheadBytes;
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } sizeLimit)
        {
            sizeLimit.MaxRequestBodySize = maxRequestBytes;
        }

        if (context.Request.ContentLength > maxRequestBytes)
        {
            return Problem(StatusCodes.Status413PayloadTooLarge, "File too large",
                $"{destination.DisplayName} accepts files up to {destination.MaxSizeMb} MB.");
        }

        if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var mediaType)
            || !mediaType.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            return Problem(StatusCodes.Status415UnsupportedMediaType, "Expected a form upload",
                "Send the file as multipart/form-data.");
        }

        var boundary = HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value;
        if (string.IsNullOrWhiteSpace(boundary))
        {
            return Problem(StatusCodes.Status400BadRequest, "Malformed upload", "The multipart boundary is missing.");
        }

        var reader = new MultipartReader(boundary, context.Request.Body)
        {
            // The reader's own default (128 MB) would cut in before the destination's limit.
            // Leave a little headroom so UploadService's limit is the one users see.
            BodyLengthLimit = destination.MaxBytes + 64 * 1024,
        };
        MultipartSection? section;
        while ((section = await reader.ReadNextSectionAsync(ct)) is not null)
        {
            if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)
                || !disposition.IsFileDisposition())
            {
                continue;
            }

            var fileName = HeaderUtilities.RemoveQuotes(
                disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value;

            var outcome = await uploads.UploadAsync(destination, section.Body, fileName, UploaderUser.From(context.User), ct);
            return outcome switch
            {
                UploadOutcome.Stored stored => Results.Created((string?)null, stored.Receipt),
                UploadOutcome.Rejected rejected => Problem(rejected.StatusCode, rejected.Title, rejected.Detail),
                _ => throw new InvalidOperationException("Unknown upload outcome."),
            };
        }

        return Problem(StatusCodes.Status400BadRequest, "No file", "The request didn't contain a file.");
    }

    /// <summary>Finds the destination and checks the caller's role. Returns an error result, or null if allowed.</summary>
    private static IResult? Resolve(string id, ClaimsPrincipal principal, UploaderOptions options, out Destination destination)
    {
        destination = options.Find(id)!;
        if (destination is null)
        {
            return Problem(StatusCodes.Status404NotFound, "Destination not found", $"There is no destination called '{id}'.");
        }

        if (!UploaderUser.From(principal).HasRole(destination.RequiredRole))
        {
            return Problem(StatusCodes.Status403Forbidden, "Not allowed",
                $"You need the '{destination.RequiredRole}' role to use {destination.DisplayName}.");
        }

        return null;
    }

    private static DestinationDto ToDto(Destination d) =>
        new(d.Id, d.DisplayName, d.Description, d.NormalisedExtensions.ToList(), d.MaxSizeMb);

    private static IResult Problem(int status, string title, string detail) =>
        Results.Problem(statusCode: status, title: title, detail: detail);
}
