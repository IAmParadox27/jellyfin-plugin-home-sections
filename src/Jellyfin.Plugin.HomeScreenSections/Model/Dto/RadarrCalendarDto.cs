using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.HomeScreenSections.Model.Dto
{
    public class RadarrCalendarDto : ArrDtoBase
    {
        [JsonPropertyName("year")]
        public int Year { get; set; }

        [JsonPropertyName("inCinemas")]
        public DateTime? InCinemas { get; set; }

        [JsonPropertyName("physicalRelease")]
        public DateTime? PhysicalRelease { get; set; }

        [JsonPropertyName("digitalRelease")]
        public DateTime? DigitalRelease { get; set; }

        [JsonPropertyName("hasFile")]
        public bool HasFile { get; set; }

        [JsonPropertyName("path")]
        public string? Path { get; set; }

        [JsonPropertyName("genres")]
        public string[]? Genres { get; set; }

        [JsonPropertyName("certification")]
        public string? Certification { get; set; }

        [JsonPropertyName("runtime")]
        public int Runtime { get; set; }

        [JsonPropertyName("ratings")]
        public RadarrRatingsDto? Ratings { get; set; }
    }

    public class RadarrRatingsDto
    {
        [JsonPropertyName("imdb")]
        public ArrRatingDto? Imdb { get; set; }

        [JsonPropertyName("tmdb")]
        public ArrRatingDto? Tmdb { get; set; }

        [JsonPropertyName("rottenTomatoes")]
        public ArrRatingDto? RottenTomatoes { get; set; }
    }
}