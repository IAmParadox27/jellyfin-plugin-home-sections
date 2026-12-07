using System.Text.RegularExpressions;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.HomeScreenSections.Services
{
    /// <summary>
    /// Answers /Items/{id}/Images/{type} for the IDs in <see cref="ExternalItemImageStore"/>.
    /// Every other request is passed on to Jellyfin untouched.
    /// </summary>
    public partial class ExternalItemImageStartupFilter : IStartupFilter
    {
        private readonly IServiceProvider m_services;

        public ExternalItemImageStartupFilter(IServiceProvider services)
        {
            m_services = services;
        }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(InvokeAsync);
                next(app);
            };
        }

        // Not anchored at the start because the server may be hosted under a base URL
        [GeneratedRegex(@"/Items/(?<id>[0-9a-f]{32}|[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})/Images/(?<type>[a-z]+)(?:/\d+)?/?$", RegexOptions.IgnoreCase)]
        private static partial Regex ImagePathRegex();

        private async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            Match match = ImagePathRegex().Match(context.Request.Path.Value ?? string.Empty);

            if (!match.Success ||
                !(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) ||
                !Guid.TryParse(match.Groups["id"].Value, out Guid itemId))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            // Resolved here rather than injected, the filter is built before the plugin has finished loading
            ExternalItemImageStore store = (ExternalItemImageStore)m_services.GetService(typeof(ExternalItemImageStore))!;

            if (!store.Contains(itemId))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            byte[]? data = null;
            string? contentType = null;
            if (Enum.TryParse(match.Groups["type"].Value, true, out ImageType imageType) &&
                store.TryGetSource(itemId, imageType, out string? sourceUrl))
            {
                (data, contentType) = await store.GetImage(sourceUrl!, imageType).ConfigureAwait(false);
            }

            if (data == null || contentType == null)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            context.Response.ContentType = contentType;
            context.Response.ContentLength = data.Length;
            context.Response.Headers.CacheControl = "public, max-age=86400";

            if (HttpMethods.IsGet(context.Request.Method))
            {
                await context.Response.Body.WriteAsync(data, context.RequestAborted).ConfigureAwait(false);
            }
        }
    }
}
