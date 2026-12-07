using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.HomeScreenSections.Model.Dto
{
    public class ArrRatingDto
    {
        [JsonPropertyName("value")]
        public float Value { get; set; }
    }
}
