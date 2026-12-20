using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WatchedFilmsTracker.Source.Models;

public sealed class CommonCollectionType
{
    public List<string> DefaultColumnHeaders { get; init; } = new();
    public string Name { get; init; } = "Other";
    public string DisplayName => Name == nameof(CommonCollections.CollectionType.Series) ? "TV series" : Name;

    public BitmapImage IconSource
    {
        get
        {
            string iconName = CommonCollections.CommonCollectionsSet.TryGetValue(Name, out CommonCollectionType? known)
                ? known.Name.ToLowerInvariant()
                : "other";
            return new BitmapImage(new Uri($"pack://application:,,,/Assets/TabIcons/{iconName}.png"));
        }
    }

    public Image GetIconImage()
    {
        Image image = new Image
        {
            Source = IconSource,
            Stretch = Stretch.None
        };

        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetEdgeMode(image, EdgeMode.Aliased);

        return image;
    }
}