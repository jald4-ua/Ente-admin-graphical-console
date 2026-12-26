using EnteAdmin.Core.Tasks.Catalog;

namespace EnteAdmin.Core.Tasks;

/// <summary>
/// Todas las tareas de la app aparte de Estado y Usuarios. Órdenes de la CLI que no están, a propósito:
/// token, vault key y las órdenes «api» (secretos y peticiones sin control), completion (terminales),
/// ml export (datos para programadores), auth decrypt y la copia de códigos sin cifrar (dejarían secretos en disco)
/// y request-otp (ya lo hacen los asistentes de la CLI).
/// </summary>
public static class TaskCatalog
{
    public static IReadOnlyList<TaskDefinition> Create(TaskContext context) =>
    [
        .. AccountTasks.Create(context),
        .. PhotosTasks.Create(context),
        .. BackupTasks.Create(),
        .. CodeTasks.Create(),
        .. ToolTasks.Create(),
    ];
}
