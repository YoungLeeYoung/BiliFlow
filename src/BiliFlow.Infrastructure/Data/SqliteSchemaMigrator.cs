using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Data;

/// <summary>
/// 轻量 schema 迁移器：用 <c>PRAGMA user_version</c> 记录版本，按版本顺序执行 DDL，
/// 升级前把旧库复制一份备份。
/// <para>
/// 之所以不用 EF Core Migrations：它需要设计时包与 <c>dotnet-ef</c> 工具链，而我们的表结构目前只有一版、
/// 又是纯新增；手写 DDL 更透明，也便于在测试里对真实库断言。EF 仍负责映射与查询。
/// </para>
/// </summary>
public sealed class SqliteSchemaMigrator
{
    /// <summary>当前 schema 版本。</summary>
    public const int CurrentVersion = 1;

    private readonly string _databasePath;
    private readonly ILogger<SqliteSchemaMigrator> _logger;

    /// <summary>创建迁移器。</summary>
    /// <param name="databasePath">数据库文件绝对路径。</param>
    /// <param name="logger">日志。</param>
    public SqliteSchemaMigrator(string databasePath, ILogger<SqliteSchemaMigrator> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        _databasePath = databasePath;
        _logger = logger;
    }

    /// <summary>数据库文件绝对路径。</summary>
    public string DatabasePath => _databasePath;

    /// <summary>确保库文件与表结构为当前版本（幂等）。</summary>
    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(_databasePath);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var connection = new SqliteConnection(BuildConnectionString());
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        // WAL：读写不互相阻塞；busy_timeout：万一撞锁，驱动自己等 5 秒而不是立刻抛 SQLITE_BUSY。
        await using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000; PRAGMA synchronous=NORMAL;";
            await pragma.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var version = await ReadVersionAsync(connection, cancellationToken).ConfigureAwait(false);

        if (version >= CurrentVersion)
        {
            _logger.LogDebug("数据库已是最新结构（版本 {Version}）：{Path}", version, _databasePath);
            return;
        }

        if (version > 0 && File.Exists(_databasePath))
        {
            Backup(version);
        }

        _logger.LogInformation("数据库结构升级：{From} → {To}（{Path}）", version, CurrentVersion, _databasePath);

        for (var target = version + 1; target <= CurrentVersion; target++)
        {
            await using var transaction = (SqliteTransaction)await connection
                .BeginTransactionAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var statement in GetStatements(target))
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = statement;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await using var versionCommand = connection.CreateCommand();
            versionCommand.Transaction = transaction;
            versionCommand.CommandText = $"PRAGMA user_version = {target};";
            await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private string BuildConnectionString()
        => new SqliteConnectionStringBuilder { DataSource = _databasePath }.ToString();

    private static async Task<int> ReadVersionAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);

        return value is null or DBNull ? 0 : Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private void Backup(int version)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var backupPath = $"{_databasePath}.v{version}.{stamp}.bak";

        try
        {
            File.Copy(_databasePath, backupPath, overwrite: true);
            _logger.LogInformation("已备份旧数据库：{Backup}", backupPath);
        }
        catch (IOException ex)
        {
            // 备份失败不阻断启动：DDL 都是幂等的 IF NOT EXISTS，最坏情况是重复执行。
            _logger.LogWarning(ex, "备份旧数据库失败，继续升级：{Backup}", backupPath);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "备份旧数据库被拒绝，继续升级：{Backup}", backupPath);
        }
    }

    private static string[] GetStatements(int version) => version switch
    {
        1 => Version1,
        _ => [],
    };

    private static readonly string[] Version1 =
    [
        """
        CREATE TABLE IF NOT EXISTS "DownloadItems" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_DownloadItems" PRIMARY KEY,
            "VideoId" TEXT NOT NULL,
            "PageIndex" INTEGER NOT NULL,
            "Title" TEXT NOT NULL,
            "PartTitle" TEXT NULL,
            "UploaderName" TEXT NULL,
            "ThumbnailUrl" TEXT NULL,
            "DurationSeconds" INTEGER NULL,
            "Container" TEXT NOT NULL,
            "QualityLabel" TEXT NULL,
            "VideoFormatId" TEXT NULL,
            "VideoCodec" TEXT NULL,
            "AudioFormatId" TEXT NULL,
            "AudioCodec" TEXT NULL,
            "Height" INTEGER NULL,
            "Width" INTEGER NULL,
            "FilePath" TEXT NULL,
            "FileSizeBytes" INTEGER NULL,
            "Outcome" INTEGER NOT NULL,
            "FailureCode" TEXT NULL,
            "FailureMessage" TEXT NULL,
            "AttemptCount" INTEGER NOT NULL DEFAULT 0,
            "SourceUrl" TEXT NOT NULL,
            "CreatedAtUtc" INTEGER NOT NULL,
            "StartedAtUtc" INTEGER NULL,
            "CompletedAtUtc" INTEGER NULL,
            "LastUpdatedUtc" INTEGER NOT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS "DownloadAttempts" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_DownloadAttempts" PRIMARY KEY,
            "DownloadItemId" TEXT NOT NULL,
            "AttemptNumber" INTEGER NOT NULL,
            "StartedAtUtc" INTEGER NOT NULL,
            "EndedAtUtc" INTEGER NULL,
            "Outcome" INTEGER NOT NULL,
            "FailureCode" TEXT NULL,
            "ErrorMessage" TEXT NULL,
            "BytesDownloaded" INTEGER NULL,
            "AverageSpeedBytesPerSecond" REAL NULL,
            "YtDlpVersion" TEXT NULL,
            CONSTRAINT "FK_DownloadAttempts_DownloadItems_DownloadItemId"
                FOREIGN KEY ("DownloadItemId") REFERENCES "DownloadItems" ("Id") ON DELETE CASCADE
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_DownloadItems_CreatedAtUtc" ON "DownloadItems" ("CreatedAtUtc" DESC);""",
        """CREATE INDEX IF NOT EXISTS "IX_DownloadItems_Status" ON "DownloadItems" ("Outcome");""",
        """CREATE INDEX IF NOT EXISTS "IX_DownloadItems_VideoId_PageIndex" ON "DownloadItems" ("VideoId", "PageIndex");""",
        """CREATE INDEX IF NOT EXISTS "IX_DownloadItems_FilePath" ON "DownloadItems" ("FilePath");""",
        """CREATE INDEX IF NOT EXISTS "IX_DownloadAttempts_DownloadItemId" ON "DownloadAttempts" ("DownloadItemId");""",
        """CREATE INDEX IF NOT EXISTS "IX_DownloadAttempts_StartedAtUtc" ON "DownloadAttempts" ("StartedAtUtc");""",
    ];
}
