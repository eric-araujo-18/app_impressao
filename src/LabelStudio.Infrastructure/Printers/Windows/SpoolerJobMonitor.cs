using System.Globalization;
using LabelStudio.Application.Printing;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Infrastructure.Printers.Windows;

/// <summary>
/// Observa um trabalho por alguns segundos. Sair da fila significa apenas que o Windows terminou de transmitir os dados;
/// não é prova de que a etiqueta foi impressa.
/// </summary>
internal static class SpoolerJobMonitor
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan MonitorLimit = TimeSpan.FromSeconds(12);

    /// <summary>O Windows registra a falha cerca de um segundo depois de retirar o trabalho da fila.</summary>
    private static readonly TimeSpan FailureLogLimit = TimeSpan.FromMilliseconds(1600);

    /// <param name="queueName">Fila que recebeu o trabalho.</param>
    /// <param name="jobId">Número do trabalho.</param>
    /// <param name="startedAtUtc">Momento anterior ao envio, usado para procurar falhas registradas pelo Windows.</param>
    /// <param name="cancellationToken">Interrompe a observação; o trabalho continua na fila.</param>
    public static async Task<PrintResult> WaitAsync(
        string queueName,
        int jobId,
        DateTime startedAtUtc,
        CancellationToken cancellationToken)
    {
        var reference = jobId.ToString(CultureInfo.InvariantCulture);
        var deadline = DateTime.UtcNow + MonitorLimit;
        var lastStatus = JobStatus.None;
        while (DateTime.UtcNow < deadline)
        {
            var status = await Task.Run(() => PrintSpooler.GetJobStatus(queueName, jobId), cancellationToken);
            if (status is null || status.Value.HasFlag(JobStatus.Complete) || status.Value.HasFlag(JobStatus.Printed))
            {
                return await DescribeFinishedAsync(queueName, reference, lastStatus, startedAtUtc, cancellationToken);
            }

            lastStatus = status.Value;
            await Task.Delay(PollInterval, cancellationToken);
        }

        var problem = SpoolerStatusText.DescribeProblem(lastStatus);
        return new PrintResult(
            PrintOutcome.Queued,
            problem is null
                ? "O trabalho está na fila do Windows e ainda não foi transmitido por completo. Confira se a impressora está ligada."
                : $"O trabalho está parado na fila do Windows: {problem}.",
            reference);
    }

    private static async Task<PrintResult> DescribeFinishedAsync(
        string queueName,
        string reference,
        JobStatus lastStatus,
        DateTime startedAtUtc,
        CancellationToken cancellationToken)
    {
        if (lastStatus.HasFlag(JobStatus.Deleting) || lastStatus.HasFlag(JobStatus.Deleted))
        {
            return new PrintResult(PrintOutcome.Failed, "O trabalho foi cancelado na fila do Windows.", reference);
        }

        return await WasDiscardedAsync(queueName, startedAtUtc, cancellationToken)
            ? new PrintResult(
                PrintOutcome.Failed,
                "O Windows recebeu o trabalho, mas não conseguiu processá-lo nesta impressora. Confira se a linguagem escolhida é a que ela aceita ou use o driver do Windows.",
                reference)
            : new PrintResult(
                PrintOutcome.SpoolerCompleted,
                "O Windows terminou de enviar os dados. Confira se as etiquetas saíram corretamente.",
                reference);
    }

    private static async Task<bool> WasDiscardedAsync(string queueName, DateTime startedAtUtc, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + FailureLogLimit;
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(PollInterval, cancellationToken);
            if (await Task.Run(() => PrintFailureLog.HasFailure(queueName, startedAtUtc), cancellationToken))
            {
                return true;
            }
        }

        return false;
    }
}
