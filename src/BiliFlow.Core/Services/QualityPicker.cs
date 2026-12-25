using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>按目录原有顺序打破同分选项之间的平局。</summary>
public static class QualityPicker
{
    public static QualityOption? Choose(IEnumerable<QualityOption> options, QualityPreset preset, QualityOption? preferred = null)
    {
        if (preferred is not null)
        {
            return options.Where(x => x.IsAudioOnly == preferred.IsAudioOnly)
                .OrderByDescending(x => x.Selector == preferred.Selector && x.Height == preferred.Height && x.Codec == preferred.Codec)
                .ThenByDescending(x => x.Height <= preferred.Height)
                .ThenBy(x => Math.Abs((x.Height ?? 0) - (preferred.Height ?? 0)))
                .ThenByDescending(x => x.Codec == preferred.Codec)
                .ThenByDescending(x => x.Fps == preferred.Fps)
                .FirstOrDefault();
        }

        return options.OrderBy(x => x.IsAudioOnly)
            .ThenByDescending(x => preset switch
            {
                QualityPreset.FullHd => x.Height is > 0 and <= 1080,
                QualityPreset.Compatible => x.Codec == "AVC",
                QualityPreset.Compact => x.Codec is "HEVC" or "AV1",
                _ => true,
            }).FirstOrDefault();
    }
}
