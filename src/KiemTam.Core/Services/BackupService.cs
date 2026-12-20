using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using KiemTam.Core.Data;
using KiemTam.Core.Models;
using KiemTam.Core.Time;

namespace KiemTam.Core.Services;

public sealed record BackupPayload(
    int SchemaVersion,
    long ExportedAt,
    AppSettings Settings,
    IReadOnlyList<TaskItem> Tasks,
    IReadOnlyList<SessionRecord> Sessions);

public sealed record BackupPreview(
    bool IsValid,
    BackupPayload? Payload,
    int TaskCount,
    int SessionCount,
    DateOnly? EarliestDate,
    DateOnly? LatestDate,
    IReadOnlyList<string> Errors);

public sealed class BackupService
{
    public const int SupportedSchemaVersion = 1;

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public OperationResult<string> ExportToJson(SessionServiceSnapshot snapshot, long nowMs)
    {
        if (snapshot.RunningSession != null)
        {
            return OperationResult<string>.Fail(
                ErrorCodes.RunningSessionExists,
                "Đang có phiên bấm giờ chạy. Vui lòng bấm Dừng trước khi xuất bản sao dữ liệu.");
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", SupportedSchemaVersion);
            writer.WriteNumber("exportedAt", nowMs);

            writer.WritePropertyName("settings");
            writer.WriteStartObject();
            writer.WriteString("timeZone", VietnamTime.TimeZoneId);
            writer.WriteBoolean("reduceMotion", snapshot.Settings.ReduceMotion);
            writer.WriteEndObject();

            writer.WritePropertyName("tasks");
            writer.WriteStartArray();
            foreach (var t in snapshot.Tasks.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("id", t.Id);
                writer.WriteString("title", t.Title);
                writer.WriteString("nextStep", t.NextStep);
                writer.WriteNumber("createdAt", t.CreatedAt);
                writer.WriteNumber("updatedAt", t.UpdatedAt);
                WriteNullableLong(writer, "pinnedAt", t.PinnedAt);
                WriteNullableLong(writer, "completedAt", t.CompletedAt);
                WriteNullableLong(writer, "archivedAt", t.ArchivedAt);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WritePropertyName("sessions");
            writer.WriteStartArray();
            foreach (var s in snapshot.Sessions.OrderBy(x => x.StartMs).ThenBy(x => x.Id, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("id", s.Id);
                writer.WriteString("taskId", s.TaskId);
                writer.WriteNumber("startMs", s.StartMs);
                WriteNullableLong(writer, "endMs", s.EndMs);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteEndObject();
        }

        var json = Encoding.UTF8.GetString(stream.ToArray());
        return OperationResult<string>.Ok(json, nowMs);
    }

    public OperationResult ExportToFile(string filePath, SessionServiceSnapshot snapshot, long nowMs)
    {
        var jsonRes = ExportToJson(snapshot, nowMs);
        if (!jsonRes.IsSuccess)
            return OperationResult.Fail(jsonRes.ErrorCode!, jsonRes.ErrorMessage!, capturedTimestampMs: nowMs);

        try
        {
            var fullPath = Path.GetFullPath(filePath);
            var dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var tmpPath = fullPath + ".tmp";
            File.WriteAllText(tmpPath, jsonRes.Value!, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tmpPath, fullPath, overwrite: true);
            return OperationResult.Ok(nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult.Fail(ErrorCodes.StorageError, $"Không thể ghi tệp sao lưu: {ex.Message}", capturedTimestampMs: nowMs);
        }
    }

    public BackupPreview ValidateFile(string filePath, long nowMs)
    {
        try
        {
            if (!File.Exists(filePath))
                return Invalid("Không tìm thấy tệp bản sao đã chọn.");

            var content = File.ReadAllText(filePath, Encoding.UTF8);
            return ValidateJson(content, nowMs);
        }
        catch (Exception ex)
        {
            return Invalid($"Không thể đọc tệp bản sao: {ex.Message}");
        }
    }

    public BackupPreview ValidateJson(string json, long nowMs)
    {
        var errors = new List<string>();
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return Invalid($"Tệp JSON không hợp lệ: {ex.Message}");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Invalid("Cấu trúc gốc của bản sao phải là một đối tượng JSON.");

            // schemaVersion
            if (!TryReadRequiredInt64(root, "schemaVersion", out var schemaVersion, errors))
            {
                // error recorded
            }
            else if (schemaVersion != SupportedSchemaVersion)
            {
                errors.Add($"Phiên bản lược đồ ({schemaVersion}) không được hỗ trợ. Chỉ chấp nhận phiên bản {SupportedSchemaVersion}.");
            }

            // exportedAt
            if (TryReadRequiredInt64(root, "exportedAt", out var exportedAt, errors))
            {
                if (exportedAt < 0)
                    errors.Add("exportedAt không hợp lệ.");
                else if (exportedAt > nowMs)
                    errors.Add($"Thời điểm xuất bản sao ({VietnamTime.FormatDateTimeSeconds(exportedAt)}) đang ở tương lai so với đồng hồ hiện tại.");
            }

            // settings
            AppSettings settings = AppSettings.Default;
            if (!root.TryGetProperty("settings", out var settingsEl) || settingsEl.ValueKind != JsonValueKind.Object)
            {
                errors.Add("Thiếu đối tượng settings hợp lệ.");
            }
            else
            {
                if (!TryReadRequiredString(settingsEl, "timeZone", out var tz, errors))
                {
                    // error recorded
                }
                else if (!string.Equals(tz, VietnamTime.TimeZoneId, StringComparison.Ordinal))
                {
                    errors.Add($"Múi giờ settings.timeZone phải là '{VietnamTime.TimeZoneId}' (nhận được '{tz}').");
                }

                if (!settingsEl.TryGetProperty("reduceMotion", out var rmEl) ||
                    (rmEl.ValueKind != JsonValueKind.True && rmEl.ValueKind != JsonValueKind.False))
                {
                    errors.Add("settings.reduceMotion phải là giá trị boolean (true/false).");
                }
                else
                {
                    settings = new AppSettings(VietnamTime.TimeZoneId, rmEl.GetBoolean());
                }
            }

            // tasks
            var tasks = new List<TaskItem>();
            var taskIds = new HashSet<string>(StringComparer.Ordinal);
            if (!root.TryGetProperty("tasks", out var tasksEl) || tasksEl.ValueKind != JsonValueKind.Array)
            {
                errors.Add("Thiếu danh sách tasks hợp lệ.");
            }
            else
            {
                int i = 0;
                foreach (var item in tasksEl.EnumerateArray())
                {
                    ValidateTask(item, i, nowMs, taskIds, tasks, errors);
                    i++;
                }
            }

            // sessions
            var sessions = new List<SessionRecord>();
            var sessionIds = new HashSet<string>(StringComparer.Ordinal);
            if (!root.TryGetProperty("sessions", out var sessionsEl) || sessionsEl.ValueKind != JsonValueKind.Array)
            {
                errors.Add("Thiếu danh sách sessions hợp lệ.");
            }
            else
            {
                int i = 0;
                foreach (var item in sessionsEl.EnumerateArray())
                {
                    ValidateSession(item, i, nowMs, taskIds, sessionIds, sessions, errors);
                    i++;
                }
            }

            // Check session overlap across ALL sessions
            if (sessions.Count > 1)
            {
                var sorted = sessions.OrderBy(s => s.StartMs).ThenBy(s => s.Id, StringComparer.Ordinal).ToArray();
                for (int i = 1; i < sorted.Length; i++)
                {
                    var prev = sorted[i - 1];
                    var curr = sorted[i];
                    if (prev.EndMs.HasValue && curr.StartMs < prev.EndMs.Value)
                    {
                        errors.Add($"Các phiên '{prev.Id}' ({VietnamTime.FormatDateTimeSeconds(prev.StartMs)}–{VietnamTime.FormatDateTimeSeconds(prev.EndMs.Value)}) và '{curr.Id}' ({VietnamTime.FormatDateTimeSeconds(curr.StartMs)}) bị chồng lấn.");
                        break;
                    }
                }
            }

            if (errors.Count > 0)
            {
                return new BackupPreview(false, null, tasks.Count, sessions.Count, null, null, errors);
            }

            DateOnly? earliest = null;
            DateOnly? latest = null;
            foreach (var s in sessions)
            {
                var dStart = VietnamTime.ToVietnamDate(s.StartMs);
                var dEnd = VietnamTime.ToVietnamDate(Math.Max(s.StartMs, (s.EndMs ?? s.StartMs) - 1));
                earliest = earliest.HasValue ? (dStart < earliest.Value ? dStart : earliest) : dStart;
                latest = latest.HasValue ? (dEnd > latest.Value ? dEnd : latest) : dEnd;
            }

            if (!earliest.HasValue && tasks.Count > 0)
            {
                foreach (var t in tasks)
                {
                    var d = VietnamTime.ToVietnamDate(t.CreatedAt);
                    earliest = earliest.HasValue ? (d < earliest.Value ? d : earliest) : d;
                    latest = latest.HasValue ? (d > latest.Value ? d : latest) : d;
                }
            }

            var payload = new BackupPayload(SupportedSchemaVersion, exportedAt, settings, tasks, sessions);
            return new BackupPreview(true, payload, tasks.Count, sessions.Count, earliest, latest, []);
        }
    }

    private static void ValidateTask(
        JsonElement item,
        int index,
        long nowMs,
        HashSet<string> taskIds,
        List<TaskItem> tasks,
        List<string> errors)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"tasks[{index}] phải là một đối tượng.");
            return;
        }

        var ok = true;
        ok &= TryReadRequiredString(item, "id", out var id, errors, $"tasks[{index}]");
        ok &= TryReadRequiredString(item, "title", out var rawTitle, errors, $"tasks[{index}]");
        ok &= TryReadRequiredString(item, "nextStep", out var nextStep, errors, $"tasks[{index}]");
        ok &= TryReadRequiredInt64(item, "createdAt", out var createdAt, errors, $"tasks[{index}]");
        ok &= TryReadRequiredInt64(item, "updatedAt", out var updatedAt, errors, $"tasks[{index}]");
        ok &= TryReadNullableInt64(item, "pinnedAt", out var pinnedAt, errors, $"tasks[{index}]");
        ok &= TryReadNullableInt64(item, "completedAt", out var completedAt, errors, $"tasks[{index}]");
        ok &= TryReadNullableInt64(item, "archivedAt", out var archivedAt, errors, $"tasks[{index}]");

        if (!ok)
            return;

        if (string.IsNullOrWhiteSpace(id))
        {
            errors.Add($"tasks[{index}].id không được rỗng.");
            return;
        }

        if (!taskIds.Add(id))
        {
            errors.Add($"ID việc bị trùng: '{id}'.");
            return;
        }

        var trimmedTitle = rawTitle.Trim();
        if (trimmedTitle.Length < 1 || trimmedTitle.Length > SqliteKiemTamRepository.MaxTitleLength)
        {
            errors.Add($"tasks[{index}].title phải dài 1–{SqliteKiemTamRepository.MaxTitleLength} ký tự sau khi cắt khoảng trắng.");
            return;
        }

        if (nextStep.Length > SqliteKiemTamRepository.MaxNextStepLength)
        {
            errors.Add($"tasks[{index}].nextStep vượt quá {SqliteKiemTamRepository.MaxNextStepLength} ký tự.");
            return;
        }

        if (createdAt < 0 || createdAt > nowMs)
            errors.Add($"tasks[{index}].createdAt không hợp lệ hoặc nằm ở tương lai.");
        if (updatedAt < createdAt || updatedAt > nowMs)
            errors.Add($"tasks[{index}].updatedAt phải >= createdAt và không ở tương lai.");
        if (pinnedAt.HasValue && (pinnedAt.Value < 0 || pinnedAt.Value > nowMs))
            errors.Add($"tasks[{index}].pinnedAt không hợp lệ hoặc nằm ở tương lai.");
        if (completedAt.HasValue && (completedAt.Value < 0 || completedAt.Value > nowMs))
            errors.Add($"tasks[{index}].completedAt không hợp lệ hoặc nằm ở tương lai.");
        if (archivedAt.HasValue && (archivedAt.Value < 0 || archivedAt.Value > nowMs))
            errors.Add($"tasks[{index}].archivedAt không hợp lệ hoặc nằm ở tương lai.");

        if (pinnedAt.HasValue && (completedAt.HasValue || archivedAt.HasValue))
            errors.Add($"tasks[{index}] ('{trimmedTitle}') không được đồng thời ghim và đã xong/lưu trữ.");

        tasks.Add(new TaskItem(id, trimmedTitle, nextStep, createdAt, updatedAt, pinnedAt, completedAt, archivedAt));
    }

    private static void ValidateSession(
        JsonElement item,
        int index,
        long nowMs,
        HashSet<string> taskIds,
        HashSet<string> sessionIds,
        List<SessionRecord> sessions,
        List<string> errors)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"sessions[{index}] phải là một đối tượng.");
            return;
        }

        var ok = true;
        ok &= TryReadRequiredString(item, "id", out var id, errors, $"sessions[{index}]");
        ok &= TryReadRequiredString(item, "taskId", out var taskId, errors, $"sessions[{index}]");
        ok &= TryReadRequiredInt64(item, "startMs", out var startMs, errors, $"sessions[{index}]");
        ok &= TryReadNullableInt64(item, "endMs", out var endMs, errors, $"sessions[{index}]");

        if (!ok)
            return;

        if (string.IsNullOrWhiteSpace(id))
        {
            errors.Add($"sessions[{index}].id không được rỗng.");
            return;
        }

        if (!sessionIds.Add(id))
        {
            errors.Add($"ID phiên bị trùng: '{id}'.");
            return;
        }

        if (!taskIds.Contains(taskId))
        {
            errors.Add($"Phiên '{id}' tham chiếu tới việc không tồn tại ('{taskId}').");
            return;
        }

        if (!endMs.HasValue)
        {
            errors.Add($"Phiên '{id}' chưa đóng (endMs = null). Bản sao khôi phục chỉ nhận các phiên đã đóng.");
            return;
        }

        if (startMs < 0 || endMs.Value > nowMs)
        {
            errors.Add($"Phiên '{id}' có mốc thời gian không hợp lệ hoặc nằm ở tương lai.");
            return;
        }

        if (startMs >= endMs.Value)
        {
            errors.Add($"Phiên '{id}' có startMs phải nhỏ hơn endMs.");
            return;
        }

        sessions.Add(new SessionRecord(id, taskId, startMs, endMs));
    }

    private static bool TryReadRequiredString(JsonElement obj, string prop, out string value, List<string> errors, string prefix = "")
    {
        value = string.Empty;
        var label = string.IsNullOrEmpty(prefix) ? prop : $"{prefix}.{prop}";
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind != JsonValueKind.String)
        {
            errors.Add($"Trường '{label}' bị thiếu hoặc không phải chuỗi.");
            return false;
        }
        value = el.GetString() ?? string.Empty;
        return true;
    }

    private static bool TryReadRequiredInt64(JsonElement obj, string prop, out long value, List<string> errors, string prefix = "")
    {
        value = 0;
        var label = string.IsNullOrEmpty(prefix) ? prop : $"{prefix}.{prop}";
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind != JsonValueKind.Number || !el.TryGetInt64(out value))
        {
            errors.Add($"Trường '{label}' bị thiếu hoặc không phải số nguyên.");
            return false;
        }
        return true;
    }

    private static bool TryReadNullableInt64(JsonElement obj, string prop, out long? value, List<string> errors, string prefix = "")
    {
        value = null;
        var label = string.IsNullOrEmpty(prefix) ? prop : $"{prefix}.{prop}";
        if (!obj.TryGetProperty(prop, out var el))
        {
            errors.Add($"Thiếu trường '{label}'.");
            return false;
        }
        if (el.ValueKind == JsonValueKind.Null)
        {
            value = null;
            return true;
        }
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var parsed))
        {
            value = parsed;
            return true;
        }
        errors.Add($"Trường '{label}' phải là số nguyên hoặc null.");
        return false;
    }

    private static void WriteNullableLong(Utf8JsonWriter writer, string name, long? value)
    {
        if (value.HasValue)
            writer.WriteNumber(name, value.Value);
        else
            writer.WriteNull(name);
    }

    private static BackupPreview Invalid(string message)
        => new(false, null, 0, 0, null, null, [message]);
}
