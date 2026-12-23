namespace EmbedDashboard.Models;

public sealed record ReaderDatabaseSnapshot(
    string Database,
    IReadOnlyList<ReaderSwiper> Swipers,
    IReadOnlyList<ReaderUnit> Readers);

public sealed record ReaderSwiper(
    string SwiperId,
    string LocationId,
    string GameId,
    int Paused,
    DateTime? LastComms,
    string Description,
    bool Retired);

public sealed record ReaderUnit(
    string ReaderId,
    string SwiperId,
    string LocationId,
    string IpAddress,
    string Type);

public sealed record ReaderDashboardLoad(
    string Database,
    IReadOnlyList<ReaderRow> Rows,
    int ActiveSwipers,
    int RetiredSwipers,
    int AttachedReaders,
    int StsReaders,
    int StpReaders,
    int PausedSwipers,
    int OrphanReaders);
