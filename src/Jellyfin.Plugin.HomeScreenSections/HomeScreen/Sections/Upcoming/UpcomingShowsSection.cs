using Jellyfin.Plugin.HomeScreenSections.Configuration;
using Jellyfin.Plugin.HomeScreenSections.Library;
using Jellyfin.Plugin.HomeScreenSections.Model.Dto;
using Jellyfin.Plugin.HomeScreenSections.Services;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeScreenSections.HomeScreen.Sections.Upcoming
{
    public class UpcomingShowsSection : UpcomingSectionBase<SonarrCalendarDto>
    {
        public override string? Section => "UpcomingShows";
        
        public override string? DisplayText { get; set; } = "Upcoming Shows";

        private readonly ExternalItemImageStore m_imageStore;

        public UpcomingShowsSection(IUserManager userManager, ILibraryManager libraryManager, IDtoService dtoService, ArrApiService arrApiService, ImageCacheService imageCacheService, ExternalItemImageStore imageStore, ILogger<UpcomingShowsSection> logger)
            : base(userManager, libraryManager, dtoService, arrApiService, imageCacheService, logger)
        {
            m_imageStore = imageStore;
        }

        protected override (string? url, string? apiKey) GetServiceConfiguration(PluginConfiguration config)
        {
            return (config.Sonarr.Url, config.Sonarr.ApiKey);
        }

        protected override (int value, TimeframeUnit unit) GetTimeframeConfiguration(PluginConfiguration config)
        {
            return (config.Sonarr.UpcomingTimeframeValue, config.Sonarr.UpcomingTimeframeUnit);
        }

        protected override SonarrCalendarDto[] GetCalendarItems(DateTime startDate, DateTime endDate)
        {
            return ArrApiService.GetArrCalendarAsync<SonarrCalendarDto>(ArrServiceType.Sonarr, startDate, endDate).GetAwaiter().GetResult() ?? [];
        }

        protected override IOrderedEnumerable<SonarrCalendarDto> FilterAndSortItems(SonarrCalendarDto[] items)
        {
            return items
                .Where(item => item.Monitored && !item.HasFile && item.AirDateUtc.HasValue)
                .OrderBy(item => item.AirDateUtc);
        }

        protected override string? GetItemPath(SonarrCalendarDto item) => item.Series?.Path;

        protected override string GetFallbackCoverUrl(SonarrCalendarDto missingItem)
        {
            return $"https://placehold.co/250x400/{GetRandomBgColor()}/FFF?text={Uri.EscapeDataString($"{missingItem.Series?.Title}\n{missingItem.Title}\nImage Not Found")}";
        }

        protected override BaseItemDto CreateDto(SonarrCalendarDto calendarItem, PluginConfiguration config)
        {
            DateTime airDate = calendarItem.AirDateUtc ?? DateTime.Now;
            string countdownText = CalculateCountdown(airDate, config);

            string episodeInfo = $"S{calendarItem.SeasonNumber:D2}E{calendarItem.EpisodeNumber:D2} - {calendarItem.Title}";

            ArrImageDto? posterImage = calendarItem.Series?.Images?.FirstOrDefault(img => 
                string.Equals(img.CoverType, "poster", StringComparison.OrdinalIgnoreCase));

            string sourceImageUrl = posterImage?.RemoteUrl ?? GetFallbackCoverUrl(calendarItem);
            string cachedImageUrl = GetCachedImageUrl(sourceImageUrl);

            // Create provider IDs to store external image URL and metadata
            Dictionary<string, string> providerIds = new Dictionary<string, string>
            {
                { "SonarrSeriesId", calendarItem.SeriesId.ToString() },
                { "SonarrEpisodeId", calendarItem.Id.ToString() },
                { "EpisodeInfo", episodeInfo },
                { "FormattedDate", countdownText },
                { "SonarrPoster", cachedImageUrl }
            };

            BaseItemDto dto = new BaseItemDto
            {
                Name = calendarItem.Series?.Title ?? "Unknown Series",
                Type = BaseItemKind.Episode,
                PremiereDate = calendarItem.AirDateUtc,
                SeriesName = calendarItem.Series?.Title,
                IndexNumber = calendarItem.EpisodeNumber,
                ParentIndexNumber = calendarItem.SeasonNumber,
                ProviderIds = providerIds,
                // Native clients don't read the provider IDs, so the countdown and episode go in the description too.
                // Unaired episodes often have no description yet, so fall back to the series one
                Overview = $"{countdownText} | {episodeInfo}\n{(string.IsNullOrWhiteSpace(calendarItem.Overview) ? calendarItem.Series?.Overview : calendarItem.Overview)}".TrimEnd(),
                Genres = calendarItem.Series?.Genres,
                OfficialRating = calendarItem.Series?.Certification,
                CommunityRating = calendarItem.Series?.Ratings?.Value is > 0 and float seriesRating ? seriesRating : null,
                UserData = new UserItemDataDto
                {
                    Key = $"upcoming-{calendarItem.Id}",
                    PlaybackPositionTicks = 0,
                    IsFavorite = false
                }
            };

            AddImages(m_imageStore, dto, $"sonarr-episode-{calendarItem.Id}", sourceImageUrl, calendarItem.Series?.Images);

            return dto;
        }

        protected override string GetServiceName() => "Sonarr";

        protected override string GetSectionName() => "upcoming shows";

        public override IEnumerable<IHomeScreenSection> CreateInstances(Guid? userId, int instanceCount)
        {
            yield return new UpcomingShowsSection(UserManager, LibraryManager, DtoService, ArrApiService, ImageCacheService, m_imageStore, (ILogger<UpcomingShowsSection>)Logger)
            {
                DisplayText = DisplayText,
                AdditionalData = AdditionalData,
                OriginalPayload = OriginalPayload
            };
        }
        
        public override HomeScreenSectionInfo GetInfo()
        {
            return new HomeScreenSectionInfo
            {
                Section = Section,
                DisplayText = DisplayText,
                AdditionalData = AdditionalData,
                Route = Route,
                Limit = Limit ?? 1,
                OriginalPayload = OriginalPayload,
                ViewMode = SectionViewMode.Portrait,
                AllowViewModeChange = false,
                ContainerClass = "upcoming-shows-section",
                PluginConfigurationOptions = (this as IHomeScreenSection).GetPluginConfigurationOptions().ToArray()
            };
        }
    }
}
