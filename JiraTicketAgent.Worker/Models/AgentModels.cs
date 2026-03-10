namespace JiraTicketAgent.Worker.Models;

// ── Ticket de Jira ────────────────────────────────────────
public record JiraTicket(
    string Key,              // "SD-12345"
    string Summary,          // título del ticket
    string Description,      // descripción completa
    string Status,           // estado actual en Jira
    string? Assignee,        // null = sin asignar
    string Reporter,         // quien lo creó
    string Project,          // clave del proyecto "SD", "IT", etc.
    List<JiraAttachment> Attachments,
    DateTime Created
);

public record JiraAttachment(
    string Id,
    string Filename,
    string MimeType,
    string Url
);

// ── Configuración por proyecto ────────────────────────────
public record ProjectConfig(
    string ProjectKey,           // "SD", "IT", "HR", etc.
    string ProjectName,
    List<string> RequiredFields, // qué campos son obligatorios
    string? CustomInstructions,  // instrucciones extra para Claude
    string StatusIncomplete,     // nombre del estado "Pendiente info"
    string StatusReady           // nombre del estado "En análisis"
);

// ── Resultado del análisis de Claude ─────────────────────
public record ValidationResult(
    bool IsComplete,             // ¿tiene toda la info necesaria?
    List<string> MissingFields,  // qué falta
    List<string> PresentFields,  // qué tiene
    string Summary,              // resumen legible del análisis
    string CommentForReporter,   // mensaje a postear en Jira
    int ConfidenceScore          // 0-100 qué tan seguro está Claude
);

// ── Resultado del procesamiento completo ─────────────────
public record TicketProcessResult(
    string TicketKey,
    bool Processed,
    ValidationResult? Validation,
    string? Error
);
