using Jellyfin.Plugin.HomeScreenSections.Configuration;
using Jellyfin.Plugin.HomeScreenSections.Helpers;
using Jellyfin.Plugin.HomeScreenSections.Library;
using Jellyfin.Plugin.HomeScreenSections.Model.Dto;
using Jellyfin.Plugin.HomeScreenSections.Services;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeScreenSections.HomeScreen.Sections
{
    public abstract class UpcomingSectionBase<T> : IHomeScreenSection where T : class
    {
        public abstract string? Section { get; }
        public abstract string? DisplayText { get; set; }
        public virtual int? Limit => 1;
        public virtual string? Route => null;
        public string? AdditionalData { get; set; }
        public object? OriginalPayload { get; set; } = null;
        
        protected IUserManager UserManager { get; }
        protected ILibraryManager LibraryManager { get; }
        protected IDtoService DtoService { get; }
        protected ArrApiService ArrApiService { get; }
        protected ImageCacheService ImageCacheService { get; }
        protected ILogger Logger { get; }

        protected UpcomingSectionBase(IUserManager userManager, ILibraryManager libraryManager, IDtoService dtoService, ArrApiService arrApiService, ImageCacheService imageCacheService, ILogger logger)
        {
            UserManager = userManager;
            LibraryManager = libraryManager;
            DtoService = dtoService;
            ArrApiService = arrApiService;
            ImageCacheService = imageCacheService;
            Logger = logger;
        }

        public QueryResult<BaseItemDto> GetResults(HomeScreenSectionPayload payload, IQueryCollection queryCollection)
        {
            try
            {
                PluginConfiguration? config = HomeScreenSectionsPlugin.Instance?.Configuration;
                if (config == null)
                {
                    Logger.LogWarning("Plugin configuration not available");
                    return new QueryResult<BaseItemDto>();
                }

                // Check if service is configured
                (string? url, string? apiKey) = GetServiceConfiguration(config);
                if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(apiKey))
                {
                    Logger.LogWarning("{ServiceName} URL or API key not configured, skipping {SectionName}", GetServiceName(), GetSectionName());
                    return new QueryResult<BaseItemDto>();
                }

                DateTime startDate = DateTime.UtcNow;
                (int timeframeValue, TimeframeUnit timeframeUnit) = GetTimeframeConfiguration(config);
                DateTime endDate = ArrApiService.CalculateEndDate(startDate, timeframeValue, timeframeUnit);
                
                Logger.LogDebug("Fetching {SectionName} from {StartDate} to {EndDate}", GetSectionName(), startDate, endDate);

                T[] calendarItems = GetCalendarItems(startDate, endDate);
                
                if (calendarItems == null || calendarItems.Length == 0)
                {
                    Logger.LogDebug("No {SectionName} found from {ServiceName}", GetSectionName(), GetServiceName());
                    return new QueryResult<BaseItemDto>();
                }

                T[] upcomingItems = [.. FilterAndSortItems(calendarItems).Take(16)];

                if (config.FilterUpcomingByLibraryAccess)
                {
                    upcomingItems = FilterByLibraryAccess(upcomingItems, payload.UserId);
                }

                Logger.LogDebug("Found {Count} upcoming items after filtering", upcomingItems.Length);

                BaseItemDto[] dtoItems = [.. upcomingItems.Select(item => CreateDto(item, config))];

                return new QueryResult<BaseItemDto>(dtoItems);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error fetching {SectionName} from {ServiceName}", GetSectionName(), GetServiceName());
                return new QueryResult<BaseItemDto>();
            }
        }

        private T[] FilterByLibraryAccess(T[] items, Guid userId)
        {
            User? user = UserManager.GetUserById(userId);
            if (user == null)
            {
                return items;
            }

            VirtualFolderInfo[] allFolders = [.. LibraryManager.GetVirtualFolders()];
            if (allFolders.Length == 0)
            {
                return items;
            }

            VirtualFolderInfo[] permittedFolders = allFolders.FilterToUserPermitted(LibraryManager, user);

            string[] allLocations = [.. allFolders.SelectMany(folder => folder.Locations)];
            string[] permittedLocations = [.. permittedFolders.SelectMany(folder => folder.Locations)];

            return [.. items.Where(item => IsItemAccessible(GetItemPath(item), allLocations, permittedLocations))];
        }

        private static bool IsItemAccessible(string? itemPath, string[] allLocations, string[] permittedLocations)
        {
            if (string.IsNullOrEmpty(itemPath))
            {
                return true;
            }

            string normalizedItemPath = NormalizePath(itemPath);

            // The *arr instance may be using a different mount point/path mapping than Jellyfin,
            // in which case we can't tell which library the item would belong to, so default to showing it.
            bool matchesKnownLibrary = allLocations.Any(location => normalizedItemPath.StartsWith(NormalizePath(location), StringComparison.OrdinalIgnoreCase));
            if (!matchesKnownLibrary)
            {
                return true;
            }

            return permittedLocations.Any(location => normalizedItemPath.StartsWith(NormalizePath(location), StringComparison.OrdinalIgnoreCase));
        }

        private static string NormalizePath(string path)
        {
            return path.Replace('\\', '/').TrimEnd('/');
        }

        protected string CalculateCountdown(DateTime releaseDate, PluginConfiguration config)
        {
            DateTime releaseDateLocal = releaseDate.ToLocalTime();
            // Calculate the difference in calendar days
            int totalDays = (releaseDateLocal.Date - DateTime.Now.Date).Days;
            
            string countdownText = totalDays switch
            {
                <= 0 => "Today!",
                < 7 => $"{totalDays} {(totalDays == 1 ? "Day" : "Days")}",
                < 30 => FormatTimeUnit(totalDays / 7, totalDays % 7, "Week", "Day"),
                < 365 => FormatTimeUnit(totalDays / 30, (totalDays % 30) / 7, "Month", "Week"),
                _ => FormatTimeUnit(totalDays / 365, (totalDays % 365) / 30, "Year", "Month")
            };

            return $"{countdownText} - {ArrApiService.FormatDate(releaseDateLocal, config.DateFormat, config.DateDelimiter)}";
        }

        private static string FormatTimeUnit(int primaryValue, int secondaryValue, string primaryUnit, string secondaryUnit)
        {
            string primaryText = $"{primaryValue} {(primaryValue == 1 ? primaryUnit : $"{primaryUnit}s")}";
            
            if (secondaryValue > 0)
            {
                string secondaryText = $"{secondaryValue} {(secondaryValue == 1 ? secondaryUnit : $"{secondaryUnit}s")}";
            return $"{primaryText}, {secondaryText}";
            }
            
            return primaryText;
        }

        protected static string GetRandomBgColor()
        {
            return $"{Random.Shared.Next(0, 128):X2}{Random.Shared.Next(0, 128):X2}{Random.Shared.Next(0, 128):X2}";
        }

        protected virtual string GetFallbackCoverUrl(T missingItem)
        {
            return $"https://placehold.co/250x400/{GetRandomBgColor()}/FFF?text={Uri.EscapeDataString("Unknown Item\nImage Not Found")}";
        }
        
        protected string GetCachedImageUrl(string? sourceUrl)
        {
            return ImageCacheHelper.GetCachedImageUrl(ImageCacheService, sourceUrl, Logger);
        }

        /// <summary>
        /// Gives the item a stable ID and image tags so that native clients can show its poster, backdrop and logo.
        /// The web client uses the poster URL in the provider IDs instead.
        /// </summary>
        protected static void AddImages(ExternalItemImageStore imageStore, BaseItemDto dto, string itemKey, string posterUrl, ArrImageDto[]? images)
        {
            Dictionary<ImageType, string> sources = new Dictionary<ImageType, string> { { ImageType.Primary, posterUrl } };

            AddImageSource(sources, ImageType.Backdrop, images, "fanart");
            AddImageSource(sources, ImageType.Logo, images, "clearlogo");

            dto.Id = ExternalItemImageStore.CreateItemId(itemKey);
            dto.ImageTags = sources
                .Where(x => x.Key != ImageType.Backdrop)
                .ToDictionary(x => x.Key, x => ExternalItemImageStore.CreateImageTag(x.Value));
            dto.BackdropImageTags = sources.TryGetValue(ImageType.Backdrop, out string? backdropUrl)
                ? [ExternalItemImageStore.CreateImageTag(backdropUrl)]
                : [];
            dto.PrimaryImageAspectRatio = 2d / 3d;

            imageStore.Register(dto.Id, sources);
        }

        private static void AddImageSource(Dictionary<ImageType, string> sources, ImageType imageType, ArrImageDto[]? images, string coverType)
        {
            string? url = images?.FirstOrDefault(img => string.Equals(img.CoverType, coverType, StringComparison.OrdinalIgnoreCase))?.RemoteUrl;

            if (!string.IsNullOrEmpty(url))
            {
                sources[imageType] = url;
            }
        }

        // Abstract methods that subclasses must implement
        protected abstract (string? url, string? apiKey) GetServiceConfiguration(PluginConfiguration config);
        protected abstract (int value, TimeframeUnit unit) GetTimeframeConfiguration(PluginConfiguration config);
        protected abstract T[] GetCalendarItems(DateTime startDate, DateTime endDate);
        protected abstract IOrderedEnumerable<T> FilterAndSortItems(T[] items);
        protected abstract string? GetItemPath(T item);
        protected abstract BaseItemDto CreateDto(T item, PluginConfiguration config);
        protected abstract string GetServiceName();
        protected abstract string GetSectionName();

        public abstract IEnumerable<IHomeScreenSection> CreateInstances(Guid? userId, int instanceCount);
        public abstract HomeScreenSectionInfo GetInfo();
    }
}