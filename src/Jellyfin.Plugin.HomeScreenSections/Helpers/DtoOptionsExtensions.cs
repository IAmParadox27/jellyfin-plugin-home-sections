using MediaBrowser.Controller.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;

namespace Jellyfin.Plugin.HomeScreenSections.Helpers
{
    public static class DtoOptionsExtensions
    {
        /// <summary>
        /// Adds the details that clients such as Wholphin show for the focused item of a home row.
        /// They only have the section response to work with, so anything left out here is not shown.
        /// Ratings need no entry, Jellyfin always includes them.
        /// </summary>
        public static DtoOptions WithDisplayDetails(this DtoOptions options)
        {
            options.Fields = options.Fields.Union(new[] { ItemFields.Overview, ItemFields.Genres }).ToArray();
            options.ImageTypes = options.ImageTypes.Union(new[] { ImageType.Logo }).ToArray();

            return options;
        }
    }
}
