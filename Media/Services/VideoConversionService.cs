using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Threading;
using System.Transactions;
using System.Threading.Tasks;
using Kafe.Diagnostics;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Data.Options;
using Kafe.Data.Services;
using Kafe.Media.Diagnostics;
using Marten;
using Marten.Linq;
using Marten.Linq.MatchesSql;
using Marten.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kafe.Media.Services;

public class VideoConversionService(
    IDocumentSession db,
    ILogger<VideoConversionService> logger,
    IOptions<VideoConversionOptions> options,
    KafeTypeRegistry typeRegistry,
    KafeObjectFactory kafeObjectFactory,
    ShardService shardService,
    IMediaService mediaService,
    StorageService storageService
)
{
    public async Task<VideoConversionInfo?> Load(
        Hrib id,
        CancellationToken ct = default
    )
    {
        return (await db.KafeLoadAsync<VideoConversionInfo>(id, token: ct)).GetValueOrDefault();
    }

    public async Task<ImmutableArray<VideoConversionInfo>> LoadMany(
        IEnumerable<Hrib> ids,
        CancellationToken ct = default
    )
    {
        return (await db.KafeLoadManyAsync<VideoConversionInfo>([.. ids], ct)).Unwrap();
    }

    public async Task<Err<VideoConversionInfo>> Upsert(VideoConversionInfo conversion, CancellationToken ct = default)
    {
        return await Upsert(db, conversion, saveChanges: true, ct);
    }

    private async Task<Err<VideoConversionInfo>> Upsert(
        IDocumentSession session,
        VideoConversionInfo conversion,
        bool saveChanges,
        CancellationToken ct
    )
    {
        var idErr = Hrib.TryParseValid(conversion.Id, shouldReplaceEmpty: true);
        if (idErr.HasError)
        {
            return new Err<VideoConversionInfo>(idErr.Diagnostic).ForParameter(c => c.Id);
        }

        var videoIdErr = Hrib.TryParseValid(conversion.VideoId);
        if (videoIdErr.HasError)
        {
            return new Err<VideoConversionInfo>(videoIdErr.Diagnostic).ForParameter(c => c.VideoId);
        }

        var id = idErr.Value;
        var videoId = videoIdErr.Value;

        var shardErr = await shardService.Load(videoId, ct);
        if (shardErr.HasError)
        {
            return shardErr.Diagnostic;
        }

        var shard = shardErr.Value;

        if (shard.Payload.Value is not MediaInfo)
        {
            return Err.Fail(new MediaConversionBadShardTypeDiagnostic(videoId, shard.Payload.GetType()));
        }

        var stream = await session.Events.FetchForWriting<VideoConversionInfo>(id.ToString(), cancellation: ct);
        if (stream.Aggregate is null)
        {
            var created = new VideoConversionCreated(
                ConversionId: id.ToString(),
                VideoId: videoId.ToString(),
                Variant: conversion.Variant
            );
            session.Events.KafeStartStream<VideoConversionInfo>(id, created);
            await session.SaveChangesAsync(ct);
            stream = await session.Events.FetchForWriting<VideoConversionInfo>(id.ToString(), cancellation: ct);
            if (stream.Aggregate is null)
            {
                throw new InvalidOperationException("Failed to create a new video conversion.");
            }
        }

        if (conversion is { IsCompleted: true, HasFailed: true })
        {
            throw new InvalidOperationException("The video conversion cannot succeed and fail at the same time.");
        }

        if (conversion.IsCompleted && !stream.Aggregate.IsCompleted)
        {
            if (stream.Aggregate.HasFailed)
            {
                return Err.Fail(new MediaConversionAlreadyFailed(id));
            }

            stream.AppendOne(
                new VideoConversionCompleted(id.ToString())
            );
        }

        if (conversion.HasFailed
            && stream.Aggregate.HasFailed
            && conversion.Error != (LocalizedString?)stream.Aggregate.Error
        )
        {
            return Err.Fail(new MediaConversionAlreadyCompleted(id));
        }

        if ((conversion.HasFailed || !LocalizedString.IsNullOrEmpty(conversion.Error))
            && !stream.Aggregate.HasFailed
        )
        {
            if (stream.Aggregate.IsCompleted)
            {
                return Err.Fail(new MediaConversionAlreadyCompleted(id));
            }

            stream.AppendOne(new VideoConversionFailed(id.ToString(), conversion.Error));
        }

        if (!saveChanges)
        {
            return conversion;
        }

        await session.SaveChangesAsync(ct);
        return await session.Events.RequireLatest<VideoConversionInfo>(id, ct);
    }

    public record VideoConversionFilter(
        bool? IsCompleted = false,
        bool? HasFailed = false,
        bool ShouldFetchLatestOnly = true
    );

    public async Task<ImmutableArray<VideoConversionInfo>> List(
        VideoConversionFilter? filter = null,
        CancellationToken ct = default
    )
    {
        filter ??= new VideoConversionFilter();

        if (!filter.ShouldFetchLatestOnly)
        {
            var query = db.Query<VideoConversionInfo>();
            if (filter.IsCompleted is not null)
            {
                var isCompleted = filter.IsCompleted.Value;
                query = (IMartenQueryable<VideoConversionInfo>)query.Where(v => v.IsCompleted == isCompleted);
            }

            if (filter.HasFailed is not null)
            {
                var hasFailed = filter.HasFailed.Value;
                query = (IMartenQueryable<VideoConversionInfo>)query.Where(v => v.HasFailed == hasFailed);
            }

            return [.. await query.ToListAsync(ct)];
        }

        var sb = new StringBuilder();
        sb.Append(
            $"""
             SELECT a.id, a.data, a.mt_version
             FROM {db.DocumentStore.Options.Schema.For<VideoConversionInfo>()} AS a
                 LEFT OUTER JOIN {db.DocumentStore.Options.Schema.For<VideoConversionInfo>()} AS b
             	    ON a.data ->> '{nameof(VideoConversionInfo.VideoId)}' = b.data ->> '{nameof(VideoConversionInfo.VideoId)}'
             		    AND a.data ->> '{nameof(VideoConversionInfo.Variant)}' = b.data ->> '{nameof(VideoConversionInfo.Variant)}'
             		    AND (a.data ->> '{nameof(VideoConversionInfo.CreatedAt)}')::timestamptz < (b.data ->> '{nameof(VideoConversionInfo.CreatedAt)}')::timestamptz
                 WHERE b.id IS NULL
             """
        );
        if (filter.IsCompleted is not null)
        {
            var isCompleted = filter.IsCompleted.Value;
            sb.Append($" AND ((a.data ->> '{nameof(VideoConversionInfo.IsCompleted)}')::boolean = {isCompleted})");
        }

        if (filter.HasFailed is not null)
        {
            var hasFailed = filter.HasFailed.Value;
            sb.Append($" AND ((a.data ->> '{nameof(VideoConversionInfo.HasFailed)}')::boolean = {hasFailed})");
        }

        return [.. await db.AdvancedSql.QueryAsync<VideoConversionInfo>(sb.ToString(), ct)];
    }

    public record VideoShardFilter(
        bool? IsOriginal = true,
        TimeSpan? Age = null,
        bool? IsCorrupted = false,
        bool? HasAnyCompletedOrFailedConversions = false
    );

    public IMartenQueryable<ShardInfo> QueryVideoShards(VideoShardFilter? filter = null)
    {
        filter ??= new VideoShardFilter();

        var query = shardService.Query(
            new ShardService.ShardFilter(
                ShardPayloadType: typeof(MediaInfo),
                Age: filter.Age
            )
        );

        if (filter.IsOriginal is not null)
        {
            var originalLinkType = MediaMod.Types.ShardLink.VideoConversion;
            var originalWhereSql
                = $"""
                   {(filter.IsOriginal == true ? "NOT" : "")} jsonb_path_exists(
                      d.data,
                      '$.{nameof(ShardInfo.Links)}[*] ? (@.{nameof(KafeObject.Type)} == "{originalLinkType.ToString()}")'
                   )
                   """;
            // NB: Filter out generated video shards.
            query = (IMartenQueryable<ShardInfo>)query.Where(s => s.MatchesSql('^', originalWhereSql));
        }

        if (filter.IsCorrupted is not null)
        {
            var isCorrupted = filter.IsCorrupted.Value;
            var isCorruptedSql
                = $"""
                   (d.data -> '{nameof(ShardInfo.Payload)}'
                        -> '{nameof(KafeObject.Value)}'
                        ->> '{nameof(MediaInfo.IsCorrupted)}'
                    )::boolean = ?
                   """;
            query = (IMartenQueryable<ShardInfo>)query.Where(v => v.MatchesSql(isCorruptedSql, isCorrupted));
        }

        if (filter.HasAnyCompletedOrFailedConversions is not null)
        {
            var hasCompletedOrFailedConversions = filter.HasAnyCompletedOrFailedConversions.Value;
            var hasCompletedOrFailedConversionsSql
                = $"""
                   {(hasCompletedOrFailedConversions ? "" : "NOT")} EXISTS (
                       SELECT a.*  FROM {db.DocumentStore.Options.Schema.For<VideoConversionInfo>(true)} AS a
                       LEFT OUTER JOIN {db.DocumentStore.Options.Schema.For<VideoConversionInfo>(true)} AS b
                   	    ON a.data ->> '{nameof(VideoConversionInfo.VideoId)}' = b.data ->> '{nameof(VideoConversionInfo.VideoId)}'
                   		    AND a.data ->> '{nameof(VideoConversionInfo.Variant)}' = b.data ->> '{nameof(VideoConversionInfo.Variant)}'
                   		    AND (a.data ->> '{nameof(VideoConversionInfo.CreatedAt)}')::timestamptz < (b.data ->> '{nameof(VideoConversionInfo.CreatedAt)}')::timestamptz
                       WHERE b.id is null AND a.data ->> '{nameof(VideoConversionInfo.VideoId)}' = d.id AND (
                          (a.data ->> '{nameof(VideoConversionInfo.IsCompleted)}')::boolean
                          OR (a.data ->> '{nameof(VideoConversionInfo.HasFailed)}')::boolean
                       )
                   )
                   """;
            query = (IMartenQueryable<ShardInfo>)query.Where(v => v.MatchesSql(hasCompletedOrFailedConversionsSql));
        }

        query = (IMartenQueryable<ShardInfo>)query.OrderByDescending(v => v.CreatedAt);
        return query;
    }

    /// <summary>
    /// Performs the video conversion and persists the result in the database.
    /// </summary>
    public async Task<Err<VideoConversionInfo>> ConvertVideoPersist(
        VideoConversionInfo conversion,
        CancellationToken ct
    )
    {
        using var logScope = logger.BeginScope(
            "Conversion '{ConversionId}' of '{VideoShardId}' ({Variant})",
            conversion.Id,
            conversion.VideoId,
            conversion.Variant
        );
        logger.LogInformation("Started.");

        var shardErr = await shardService.Load(conversion.VideoId, ct);
        if (shardErr.HasError)
        {
            return new Err<VideoConversionInfo>(shardErr.Diagnostic).ForParameter(c => c.VideoId);
        }

        var mediaInfo = MediaInfo.Invalid;
        try
        {
            mediaInfo = await ConvertVideo(conversion, ct);
        }
        catch (Exception e)
        {
            mediaInfo = mediaInfo with { IsCorrupted = true, Error = e.Message };
        }

        if (mediaInfo.IsCorrupted || mediaInfo.Error is not null)
        {
            logger.LogError("Failed with error.\n{Error}", mediaInfo.Error);
            conversion = conversion with
            {
                HasFailed = true,
                Error = LocalizedString.CreateInvariant(
                    mediaInfo.Error ?? "An unspecified but definitely horrific thing happened."
                )
            };
        }
        else
        {
            conversion = conversion with
            {
                IsCompleted = true
            };
        }

        if (!conversion.IsCompleted)
        {
            var err = await Upsert(conversion, ct);
            if (err.HasError)
            {
                logger.LogErr(err, "Could not persist the video conversion result in the database.");
                return err;
            }

            logger.LogInformation("Persisted an unfinished conversion.");
            return conversion;
        }

        logger.LogInformation("Succeeded.");

        using var publicationTransaction = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
        var publicationSessionOptions = SessionOptions.ForCurrentTransaction();
        foreach (var listener in db.Listeners)
        {
            publicationSessionOptions.ListenAt(listener);
        }

        await using var publicationDb = db.DocumentStore.IdentitySession(publicationSessionOptions);

        var generatedShardId = Hrib.Create();
        var generatedShardFileName = $"{shardErr.Value.Id}_{conversion.Variant}";
        publicationDb.Events.KafeStartStream<ShardInfo>(
            generatedShardId,
            new ShardCreated(
                ShardId: generatedShardId.ToString(),
                FileName: generatedShardFileName,
                CreationMethod: CreationMethod.Api,
                FileLength: mediaInfo.FileLength,
                MimeType: mediaInfo.MimeType,
                Payload: kafeObjectFactory.Wrap(mediaInfo)
            ),
            new ShardLinkAdded(
                SourceShardId: generatedShardId.ToString(),
                DestinationShardId: shardErr.Value.Id,
                LinkPayload: kafeObjectFactory.Wrap(new VideoConversionShardLink(conversion.Id))
            )
        );
        // RichEventAppender sequences appends to existing streams before start-stream actions.
        // Save the generated stream first so its creation precedes the source link in the global sequence.
        await publicationDb.SaveChangesAsync(ct);

        var sourceStream = await publicationDb.Events.KafeFetchForExclusiveWriting<ShardInfo>(shardErr.Value.Id, ct);
        if (sourceStream.HasError)
        {
            return sourceStream.Diagnostic;
        }

        var completionErr = await Upsert(publicationDb, conversion, saveChanges: false, ct);
        if (completionErr.HasError)
        {
            logger.LogErr(completionErr, "Could not persist the video conversion result in the database.");
            return completionErr;
        }

        sourceStream.Value.AppendOne(
            new ShardLinkAdded(
                SourceShardId: shardErr.Value.Id,
                DestinationShardId: generatedShardId.ToString(),
                LinkPayload: kafeObjectFactory.Wrap(new VariantShardLink { Preset = conversion.Variant })
            )
        );

        await publicationDb.SaveChangesAsync(ct);
        publicationTransaction.Complete();
        logger.LogInformation("Persisted.");

        return conversion;
    }

    public async Task<MediaInfo> ConvertVideo(VideoConversionInfo conversion, CancellationToken ct = default)
    {
        var result = MediaInfo.Invalid;
        // Check for `original` first. Without it, we can just quit.
        var originalShardUri = storageService.GetShardUri(
            id: conversion.VideoId,
            shardType: typeof(MediaInfo),
            variant: Const.OriginalShardVariant
        );
        if (originalShardUri.HasError)
        {
            // TODO: pass the error to the MediaInfo
            result = result with { IsCorrupted = true, Error = "No original variant found." };
            return result;
        }

        // Then check if the job was already done but for some reason the DB does not know it.
        // (This is here because I accidentally dropped the DB once.)
        var variantShardUri = storageService.GetShardUri(
            id: conversion.VideoId,
            shardType: typeof(MediaInfo),
            variant: conversion.Variant
        );
        if (variantShardUri.HasValue)
        {
            var variantPath = storageService.GetAbsolutePath(variantShardUri.Value);
            result = await mediaService.GetInfo(variantPath, ct);
            if (result.IsCorrupted)
            {
                logger.LogWarning("Found a corrupted variant file. Removing. Retrying.");
            }
            else
            {
                logger.LogInformation(
                    "Found a file in place of the video variant. "
                    + "Assuming it was generated by other means. Skipping conversion."
                );
                return result;
            }
        }

        // IsCorrupted is true for both corrupted and non-existent media files.
        if (result.IsCorrupted)
        {
            logger.LogInformation("Converting.");
            var videosDirUri = storageService.GetShardTypeDirectory(
                typeof(MediaInfo),
                conversion.Variant,
                ensureExists: false
            );
            if (videosDirUri is null)
            {
                throw new InvalidOperationException(
                    $"Directory for '{conversion.Variant}' videos could not be found."
                );
            }

            var videosDir = new DirectoryInfo(storageService.GetAbsolutePath(videosDirUri));
            var shardDir = videosDir.CreateSubdirectory(conversion.VideoId);

            var originalPath = storageService.GetAbsolutePath(originalShardUri.Value);
            result = await mediaService.CreateVariant(
                filePath: originalPath,
                preset: Video.GetPresetFromFileName(conversion.Variant),
                outputDir: shardDir.FullName,
                overwrite: true,
                isDryRun: options.Value.IsDry,
                token: ct
            );

            if (options.Value.IsDry)
            {
                result = result with
                {
                    IsCorrupted = true,
                    Error = "No variant has been created because dry mode is on."
                    + (string.IsNullOrEmpty(result.Error) ? "" : "\n\n" + result.Error)
                };
            }
        }

        return result;
    }

    public async Task<VideoConversionInfo?> FindConversionToHandle(CancellationToken ct = default)
    {
        var unfinishedConversions = await List(
            new VideoConversionFilter(
                IsCompleted: false,
                HasFailed: false
            ),
            ct
        );
        if (unfinishedConversions.Length > 0)
        {
            var conversion = unfinishedConversions
                .Select(c => (conversion: c, preset: Video.GetPresetFromFileName(c.Variant)))
                .Where(p => p.preset != VideoQualityPreset.Invalid && p.preset != VideoQualityPreset.Original)
                .OrderBy(p => p.preset)
                .FirstOrDefault()
                .conversion;

            if (conversion is not null)
            {
                logger.LogDebug(
                    "Found unfinished conversion '{ConversionId}' of video '{VideoShardId}' to variant '{Variant}'.",
                    conversion.Id,
                    conversion.VideoId,
                    conversion.Variant
                );
                return conversion;
            }
        }

        var sortedRanges = options.Value.FilterRanges.Order().ToImmutableArray();
        ShardInfo? video = null;
        foreach (var range in sortedRanges)
        {
            video = await FindVideoInRange(range, ct);
            if (video is not null)
            {
                break;
            }
        }

        // NB: use an "infinite" range as a fallback so not even ancient videos are omitted
        video ??= await FindVideoInRange(null, ct);

        if (video is null)
        {
            return null;
        }

        var missingVariants = GetMissingVariants(video);
        VideoConversionInfo? newConversion = null;
        foreach (var variant in missingVariants)
        {
            var err = await Upsert(
                new VideoConversionInfo(
                    Id: Hrib.EmptyValue,
                    VideoId: video.Id,
                    Variant: variant
                ),
                ct
            );
            if (err.HasError)
            {
                logger.LogErr(err, "One or more errors occurred while creating a video conversion.");
                continue;
            }

            newConversion ??= err.Value;
        }

        return newConversion;
    }

    public async Task<Err<bool>> RetryConversions(
        IEnumerable<Hrib>? ids = null,
        CancellationToken ct = default
    )
    {
        ImmutableArray<VideoConversionInfo> conversions;
        if (ids is not null)
        {
            conversions = await LoadMany(ids, ct);
        }
        else
        {
            conversions = await List(
                new VideoConversionFilter(
                    IsCompleted: null,
                    HasFailed: true
                ),
                ct
            );
        }

        logger.LogInformation("Retrying {ConversionCount} video conversions.", conversions.Length);
        foreach (var conversion in conversions)
        {
            var err = await Upsert(
                new VideoConversionInfo(
                    Id: Hrib.EmptyValue,
                    VideoId: conversion.VideoId,
                    Variant: conversion.Variant
                ),
                ct
            );
            if (err.HasError)
            {
                return err.Diagnostic;
            }
        }

        return true;
    }

    public async Task<Err<bool>> RetryOriginalAnalysis(
        IReadOnlyList<Hrib>? shardIds = null,
        CancellationToken ct = default
    )
    {
        ImmutableArray<ShardInfo> videos;
        if (shardIds is not null)
        {
            var videosErr = await shardService.LoadMany(shardIds, ct);
            if (videosErr.HasError)
            {
                return videosErr.Diagnostic;
            }

            videos = videosErr.Value;
        }
        else
        {
            videos =
            [
                ..await QueryVideoShards(
                        new VideoShardFilter(
                            IsCorrupted: true,
                            HasAnyCompletedOrFailedConversions: null
                        )
                    )
                    .ToListAsync(ct)
            ];
        }

        logger.LogInformation("Retrying {AnalysisCount} media analysis of original variants.", videos.Length);

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();

        foreach (var video in videos)
        {
            var shardUri = storageService.GetShardUri(
                id: video.Id,
                shardType: typeof(MediaInfo),
                variant: Const.OriginalShardVariant
            );
            if (shardUri.HasError)
            {
                logger.LogErr(
                    shardUri,
                    "Cound not find original variant of video shard {VideoShardId} because of the following error.",
                    video.Id
                );
                diagnostics.Add(Diagnostic.Fail(
                    new MissingShardVariantDiagnostic(video.FileName, video.Id, Const.OriginalShardVariant)
                ));
                continue;
            }

            var shardFilePath = storageService.GetAbsolutePath(shardUri.Value);
            var mediaInfo = await mediaService.GetInfo(shardFilePath, ct);
            if (mediaInfo.IsCorrupted)
            {
                diagnostics.Add(Diagnostic.Fail(new MediaAnalysisFailedDiagnostic(mediaInfo.Error)));
                logger.LogError(
                    "Retry of media analysis of video shard {VideoShardId} failed:\n{Error}",
                    video.Id,
                    mediaInfo.Error
                );
                continue;
            }

            var setErr = await shardService.SetShardPayload(video.Id, mediaInfo, ct);
            if (setErr.HasError)
            {
                diagnostics.Add(setErr.Diagnostic.Value);
            }
        }

        if (diagnostics.Count > 0)
        {
            return new Diagnostic(
                new ShardAnalysisFailedDiagnostic(typeof(MediaInfo), AnalyzerType: null),
                children: diagnostics.ToImmutable()
            );
        }

        return true;
    }

    private async Task<ShardInfo?> FindVideoInRange(
        TimeSpan? range,
        CancellationToken ct = default
    )
    {
        var query = QueryVideoShards(
            new VideoShardFilter(
                Age: range,
                IsCorrupted: false,
                HasAnyCompletedOrFailedConversions: false
            )
        );
        var video = await query.FirstOrDefaultAsync(ct);
        if (video is null)
        {
            logger.LogDebug("No video requiring conversion found in the '{Range}' range.", range);
        }

        return video;
    }

    private ImmutableArray<string> GetMissingVariants(ShardInfo video)
    {
        if (video.Payload is not { Value: MediaInfo mediaInfo })
        {
            throw new ArgumentException($"Shard '{video.Id}' does not have a media payload. Is it really a video?");
        }

        var existingVariants = (video.LinksByType.TryGetValue(typeof(VariantShardLink), out var links) ? links : [])
            .Select(l => ((VariantShardLink)l.Payload.Value).Preset)
            .OfType<string>()
            .ToImmutableArray();
        var desiredVariants = Video.GetApplicablePresets(mediaInfo);
        var missingVariants = desiredVariants.Select(p => p.ToFileName())
            .OfType<string>()
            .Except(existingVariants);
        return [.. missingVariants];
    }
}
