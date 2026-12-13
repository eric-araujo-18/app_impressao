namespace LabelStudio.Infrastructure.Printers.Windows;

/// <summary>Situação de um trabalho na fila (JOB_STATUS_*).</summary>
[Flags]
internal enum JobStatus : uint
{
    None = 0,
    Paused = 0x1,
    Error = 0x2,
    Deleting = 0x4,
    Spooling = 0x8,
    Printing = 0x10,
    Offline = 0x20,
    PaperOut = 0x40,
    Printed = 0x80,
    Deleted = 0x100,
    Blocked = 0x200,
    UserIntervention = 0x400,
    Restart = 0x800,
    Complete = 0x1000,
}

/// <summary>Situação da fila (PRINTER_STATUS_*), apenas as condições úteis ao usuário.</summary>
[Flags]
internal enum QueueStatus : uint
{
    None = 0,
    Paused = 0x1,
    Error = 0x2,
    PaperJam = 0x8,
    PaperOut = 0x10,
    PaperProblem = 0x40,
    Offline = 0x80,
    NotAvailable = 0x1000,
    NoToner = 0x40000,
    UserIntervention = 0x100000,
    DoorOpen = 0x400000,
}

/// <summary>Traduz as condições do spooler para mensagens.</summary>
internal static class SpoolerStatusText
{
    private static readonly (JobStatus Flag, string Text)[] JobProblems =
    [
        (JobStatus.Offline, "a impressora está desligada ou desconectada"),
        (JobStatus.PaperOut, "a impressora está sem etiquetas"),
        (JobStatus.Paused, "o trabalho está pausado"),
        (JobStatus.UserIntervention, "a impressora precisa de atenção"),
        (JobStatus.Blocked, "o driver não conseguiu imprimir o trabalho"),
        (JobStatus.Error, "ocorreu um erro no trabalho"),
    ];

    private static readonly (QueueStatus Flag, string Text)[] QueueProblems =
    [
        (QueueStatus.Offline, "desligada ou desconectada"),
        (QueueStatus.NotAvailable, "indisponível"),
        (QueueStatus.PaperOut, "sem etiquetas"),
        (QueueStatus.PaperJam, "com papel atolado"),
        (QueueStatus.PaperProblem, "com problema no papel"),
        (QueueStatus.DoorOpen, "com a tampa aberta"),
        (QueueStatus.NoToner, "sem ribbon"),
        (QueueStatus.Paused, "em pausa no Windows"),
        (QueueStatus.UserIntervention, "aguardando atenção"),
        (QueueStatus.Error, "com erro"),
    ];

    /// <summary>Primeira condição que impede o trabalho, ou nulo.</summary>
    public static string? DescribeProblem(JobStatus status) =>
        JobProblems.Where(problem => status.HasFlag(problem.Flag)).Select(problem => problem.Text).FirstOrDefault();

    public static IReadOnlyList<string> DescribeProblems(QueueStatus status) =>
        [.. QueueProblems.Where(problem => status.HasFlag(problem.Flag)).Select(problem => problem.Text)];
}
