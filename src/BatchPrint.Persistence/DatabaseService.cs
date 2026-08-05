using System.Text.Json;
using System.Text.Json.Serialization;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using BatchPrint.Core.Templates;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace BatchPrint.Persistence;

/// <summary>SQLite 存储（PRD 25.1：设置、模板、任务、文件元数据、历史、Windows Job ID、错误记录）</summary>
public sealed class DatabaseService : ISettingsService, ITemplateService, IHistoryService, IDisposable
{
    private readonly ILogger<DatabaseService> _logger;
    private readonly string _dbPath;
    private readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public DatabaseService(ILogger<DatabaseService> logger, ICacheService cache)
    {
        _logger = logger;
        _dbPath = Path.Combine(cache.DatabaseDirectory, "batchprint.db");
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        Initialize();
    }

    private void Initialize()
    {
        var statements = new[]
        {
            @"CREATE TABLE IF NOT EXISTS Settings (
    Key TEXT PRIMARY KEY,
    Value TEXT NOT NULL
);",
            @"CREATE TABLE IF NOT EXISTS Templates (
    Id TEXT PRIMARY KEY,
    Name TEXT NOT NULL,
    Description TEXT,
    IsBuiltIn INTEGER NOT NULL DEFAULT 0,
    TargetPrinter TEXT,
    TargetDocumentType TEXT,
    SettingsJson TEXT NOT NULL,
    MatchRule TEXT,
    Priority INTEGER NOT NULL DEFAULT 0,
    CreatedAt TEXT NOT NULL
);",
            @"CREATE TABLE IF NOT EXISTS Projects (
    Id TEXT PRIMARY KEY,
    Name TEXT NOT NULL,
    Json TEXT NOT NULL,
    CreatedAt TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL,
    PrintedAt TEXT,
    Status TEXT NOT NULL
);",
            @"CREATE TABLE IF NOT EXISTS PrintJobs (
    ProjectId TEXT NOT NULL,
    PlannedJobId TEXT NOT NULL,
    PrinterName TEXT NOT NULL,
    WindowsJobId INTEGER,
    Status TEXT NOT NULL,
    ErrorMessage TEXT,
    PRIMARY KEY (PlannedJobId)
);",
            @"CREATE TABLE IF NOT EXISTS Errors (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ProjectId TEXT,
    FilePath TEXT,
    Message TEXT NOT NULL,
    Stack TEXT,
    CreatedAt TEXT NOT NULL
);",
        };
        using var conn = Open();
        foreach (var sql in statements)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection($"Data Source={_dbPath}");
        conn.Open();
        return conn;
    }

    // ---------- 设置 ----------

    public AppSettings Get()
    {
        var defaults = new AppSettings();
        try
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Value FROM Settings WHERE Key='app'";
            var v = cmd.ExecuteScalar()?.ToString();
            if (!string.IsNullOrEmpty(v))
                return JsonSerializer.Deserialize<AppSettings>(v, _json) ?? defaults;
        }
        catch (Exception ex) { _logger.LogWarning(ex, "读取设置失败"); }
        return defaults;
    }

    public void Save(AppSettings settings)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO Settings(Key, Value) VALUES('app', @v)";
        cmd.Parameters.AddWithValue("@v", JsonSerializer.Serialize(settings, _json));
        cmd.ExecuteNonQuery();
    }

    // ---------- 模板 ----------

    public IReadOnlyList<PrintTemplate> GetTemplates()
    {
        var result = new List<PrintTemplate>(BuiltInTemplates.GetAll());
        try
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, Name, Description, TargetPrinter, TargetDocumentType, SettingsJson, MatchRule, Priority FROM Templates ORDER BY Priority DESC";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var t = new PrintTemplate
                {
                    Id = Guid.Parse(r.GetString(0)),
                    Name = r.GetString(1),
                    Description = r.IsDBNull(2) ? null : r.GetString(2),
                    TargetPrinter = r.IsDBNull(3) ? null : r.GetString(3),
                    TargetDocumentType = r.IsDBNull(4) ? null : Enum.Parse<BatchPrint.Core.Enums.DocumentType>(r.GetString(4)),
                    Settings = JsonSerializer.Deserialize<FilePrintSettings>(r.GetString(5), _json) ?? new FilePrintSettings(),
                    MatchRule = r.IsDBNull(6) ? null : r.GetString(6),
                    Priority = r.GetInt32(7),
                };
                result.Add(t);
            }
        }
        catch (Exception ex) { _logger.LogWarning(ex, "读取模板失败"); }
        return result;
    }

    public IReadOnlyList<PrintTemplate> GetBuiltInTemplates() => BuiltInTemplates.GetAll();

    public void Save(PrintTemplate template)
    {
        if (template.IsBuiltIn) throw new InvalidOperationException("内置模板不可修改");
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"INSERT OR REPLACE INTO Templates(Id, Name, Description, IsBuiltIn, TargetPrinter, TargetDocumentType, SettingsJson, MatchRule, Priority, CreatedAt)
                            VALUES(@id, @name, @desc, 0, @printer, @type, @json, @rule, @prio, @created)";
        cmd.Parameters.AddWithValue("@id", template.Id.ToString());
        cmd.Parameters.AddWithValue("@name", template.Name);
        cmd.Parameters.AddWithValue("@desc", (object?)template.Description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@printer", (object?)template.TargetPrinter ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@type", (object?)template.TargetDocumentType?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@json", JsonSerializer.Serialize(template.Settings, _json));
        cmd.Parameters.AddWithValue("@rule", (object?)template.MatchRule ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@prio", template.Priority);
        cmd.Parameters.AddWithValue("@created", template.CreatedAt.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public void Delete(Guid id)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Templates WHERE Id=@id AND IsBuiltIn=0";
        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    public PrintTemplate? MatchTemplate(PrintFileItem item)
    {
        return BuiltInTemplates.Match(item, GetTemplates());
    }

    // ---------- 历史记录 ----------

    public void SaveProject(BatchPrintProject project)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"INSERT OR REPLACE INTO Projects(Id, Name, Json, CreatedAt, UpdatedAt, PrintedAt, Status)
                            VALUES(@id, @name, @json, @created, @updated, @printed, @status)";
        cmd.Parameters.AddWithValue("@id", project.Id.ToString());
        cmd.Parameters.AddWithValue("@name", project.Name);
        cmd.Parameters.AddWithValue("@json", JsonSerializer.Serialize(project, _json));
        cmd.Parameters.AddWithValue("@created", project.CreatedAt.ToString("o"));
        cmd.Parameters.AddWithValue("@updated", project.UpdatedAt.ToString("o"));
        cmd.Parameters.AddWithValue("@printed", (object?)DBNull.Value);
        cmd.Parameters.AddWithValue("@status", project.Status.ToString());
        cmd.ExecuteNonQuery();
    }

    public void MarkPrinted(BatchPrintProject project)
    {
        project.Status = BatchPrint.Core.Enums.BatchProjectStatus.AllCompleted;
        project.UpdatedAt = DateTimeOffset.Now;
        SaveProject(project);
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Projects SET PrintedAt=@p, Status=@s WHERE Id=@id";
        cmd.Parameters.AddWithValue("@p", DateTimeOffset.Now.ToString("o"));
        cmd.Parameters.AddWithValue("@s", project.Status.ToString());
        cmd.Parameters.AddWithValue("@id", project.Id.ToString());
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<HistoryEntry> GetHistory(int limit = 50)
    {
        var result = new List<HistoryEntry>();
        try
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, Name, CreatedAt, PrintedAt, Json FROM Projects ORDER BY UpdatedAt DESC LIMIT @limit";
            cmd.Parameters.AddWithValue("@limit", limit);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var project = JsonSerializer.Deserialize<BatchPrintProject>(r.GetString(4), _json);
                if (project == null) continue;
                result.Add(new HistoryEntry
                {
                    ProjectId = project.Id,
                    TaskName = project.Name,
                    CreatedAt = project.CreatedAt,
                    PrintedAt = r.IsDBNull(3) ? null : DateTimeOffset.Parse(r.GetString(3)),
                    FileCount = project.Files.Count,
                    PageCount = project.TotalOutputPages,
                    Printers = string.Join("、", project.Files.Select(f => f.Settings.PrinterName).Where(n => !string.IsNullOrEmpty(n)).Distinct()),
                    Status = project.Status switch
                    {
                        BatchPrint.Core.Enums.BatchProjectStatus.AllCompleted => "全部完成",
                        BatchPrint.Core.Enums.BatchProjectStatus.Printing => "正在打印",
                        BatchPrint.Core.Enums.BatchProjectStatus.PartiallyCompleted => "部分完成",
                        BatchPrint.Core.Enums.BatchProjectStatus.Cancelled => "已取消",
                        _ => "草稿",
                    },
                    FailedCount = project.Files.Count(f => f.PrintStatus == BatchPrint.Core.Enums.PrintExecutionStatus.Failed),
                });
            }
        }
        catch (Exception ex) { _logger.LogWarning(ex, "读取历史失败"); }
        return result;
    }

    public BatchPrintProject? LoadProject(Guid projectId)
    {
        try
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Json FROM Projects WHERE Id=@id";
            cmd.Parameters.AddWithValue("@id", projectId.ToString());
            var json = cmd.ExecuteScalar()?.ToString();
            return json == null ? null : JsonSerializer.Deserialize<BatchPrintProject>(json, _json);
        }
        catch (Exception ex) { _logger.LogWarning(ex, "加载任务失败"); return null; }
    }

    public void DeleteHistory(Guid projectId)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Projects WHERE Id=@id";
        cmd.Parameters.AddWithValue("@id", projectId.ToString());
        cmd.ExecuteNonQuery();
    }

    public void ClearHistory()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Projects";
        cmd.ExecuteNonQuery();
    }

    public void Dispose() { }
}
