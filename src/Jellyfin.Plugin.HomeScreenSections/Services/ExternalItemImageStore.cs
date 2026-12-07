using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.HomeScreenSections.Services
{
    /// <summary>
    /// Remembers where the images of items that are not in the library come from. Native clients build image
    /// URLs from the item ID, so these have to be answered on Jellyfin's own image route.
    /// Kept in memory: it is filled again whenever a section is requested.
    /// </summary>
    public class ExternalItemImageStore
    {
        // Backdrops fill a TV screen, so they need more than the configured poster width
        private const int c_backdropMaxWidth = 1920;

        private readonly ImageCacheService m_imageCacheService;
        private readonly ConcurrentDictionary<Guid, IReadOnlyDictionary<ImageType, string>> m_sources = new();
        private readonly ConcurrentDictionary<string, SemaphoreSlim> m_downloadLocks = new();

        public ExternalItemImageStore(ImageCacheService imageCacheService)
        {
            m_imageCacheService = imageCacheService;
        }

        /// <summary>
        /// Same key gives the same ID on every request, so clients can cache the item and its images.
        /// </summary>
        public static Guid CreateItemId(string key)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes($"HomeScreenSections:{key}"));
            return new Guid(hash.AsSpan(0, 16));
        }

        /// <summary>
        /// Changes when the source image changes, which makes clients fetch it again.
        /// </summary>
        public static string CreateImageTag(string sourceUrl)
        {
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sourceUrl)), 0, 16).ToLowerInvariant();
        }

        public void Register(Guid itemId, IReadOnlyDictionary<ImageType, string> sources)
        {
            m_sources[itemId] = sources;
        }

        public bool TryGetSource(Guid itemId, ImageType imageType, out string? sourceUrl)
        {
            sourceUrl = null;
            return m_sources.TryGetValue(itemId, out IReadOnlyDictionary<ImageType, string>? sources) &&
                   sources.TryGetValue(imageType, out sourceUrl);
        }

        public bool Contains(Guid itemId)
        {
            return m_sources.ContainsKey(itemId);
        }

        public async Task<(byte[]? data, string? contentType)> GetImage(string sourceUrl, ImageType imageType)
        {
            SemaphoreSlim downloadLock = m_downloadLocks.GetOrAdd(sourceUrl, _ => new SemaphoreSlim(1, 1));
            await downloadLock.WaitAsync().ConfigureAwait(false);
            try
            {
                int cacheTimeout = HomeScreenSectionsPlugin.Instance?.Configuration.CacheTimeoutSeconds ?? 86400;

                string? cacheKey = await m_imageCacheService.GetOrCacheImage(
                    sourceUrl,
                    cacheTimeout,
                    maxWidth: imageType == ImageType.Backdrop ? c_backdropMaxWidth : null,
                    // Re-encoding to JPEG would lose the transparency of logos
                    keepOriginal: imageType == ImageType.Logo).ConfigureAwait(false);

                return cacheKey == null ? (null, null) : m_imageCacheService.GetCachedImage(cacheKey);
            }
            finally
            {
                downloadLock.Release();
            }
        }
    }
}
