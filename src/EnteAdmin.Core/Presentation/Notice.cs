using EnteAdmin.Core.Cli;

namespace EnteAdmin.Core.Presentation;

public enum NoticeLevel
{
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>Aviso en pantalla. El detalle conserva el mensaje original de la CLI.</summary>
public sealed record Notice(NoticeLevel Level, string Title, string? Message = null, string? Detail = null)
{
    public static Notice FromFailure(CliFailure failure, string? context = null) =>
        new(NoticeLevel.Error, context ?? failure.Message, context is null ? null : failure.Message, failure.TechnicalDetail);
}
