using Microsoft.Data.Sqlite;

namespace Taskix.Core;

public sealed class Database
{
	private static readonly string[] _migrations =
	[
		"""
		CREATE TABLE projects (
			id INTEGER PRIMARY KEY,
			key TEXT NOT NULL UNIQUE COLLATE NOCASE,
			name TEXT NOT NULL,
			description TEXT NOT NULL,
			next_number INTEGER NOT NULL DEFAULT 1,
			created_at TEXT NOT NULL
		);

		CREATE TABLE project_paths (
			path TEXT PRIMARY KEY COLLATE NOCASE,
			project_id INTEGER NOT NULL REFERENCES projects (id)
		);

		CREATE TABLE tasks (
			id INTEGER PRIMARY KEY,
			project_id INTEGER NOT NULL REFERENCES projects (id),
			number INTEGER NOT NULL,
			title TEXT NOT NULL,
			description TEXT NOT NULL,
			status TEXT NOT NULL,
			priority INTEGER NOT NULL,
			parent_id INTEGER REFERENCES tasks (id),
			claimed_by TEXT,
			claimed_at TEXT,
			created_at TEXT NOT NULL,
			updated_at TEXT NOT NULL,
			UNIQUE (project_id, number)
		);

		CREATE INDEX tasks_by_status ON tasks (project_id, status);
		CREATE INDEX tasks_by_parent ON tasks (parent_id);

		CREATE TABLE task_labels (
			task_id INTEGER NOT NULL REFERENCES tasks (id),
			label TEXT NOT NULL COLLATE NOCASE,
			PRIMARY KEY (task_id, label)
		);

		CREATE TABLE task_links (
			from_id INTEGER NOT NULL REFERENCES tasks (id),
			to_id INTEGER NOT NULL REFERENCES tasks (id),
			kind TEXT NOT NULL,
			PRIMARY KEY (from_id, to_id, kind)
		);

		CREATE INDEX task_links_by_target ON task_links (to_id);

		CREATE TABLE entries (
			id INTEGER PRIMARY KEY,
			project_id INTEGER NOT NULL REFERENCES projects (id),
			task_id INTEGER REFERENCES tasks (id),
			kind TEXT NOT NULL,
			body TEXT NOT NULL,
			author TEXT NOT NULL,
			created_at TEXT NOT NULL,
			reply_to INTEGER REFERENCES entries (id),
			retracted_at TEXT,
			retracted_reason TEXT
		);

		CREATE INDEX entries_by_task ON entries (task_id);
		CREATE INDEX entries_by_project ON entries (project_id, kind);
		CREATE INDEX entries_by_reply ON entries (reply_to);

		CREATE TABLE activity (
			seq INTEGER PRIMARY KEY,
			project_id INTEGER NOT NULL REFERENCES projects (id),
			task_id INTEGER REFERENCES tasks (id),
			entry_id INTEGER REFERENCES entries (id),
			actor TEXT NOT NULL,
			at TEXT NOT NULL,
			kind TEXT NOT NULL,
			field TEXT,
			old_value TEXT,
			new_value TEXT
		);

		CREATE INDEX activity_by_project ON activity (project_id, seq);
		CREATE INDEX activity_by_task ON activity (task_id, seq);

		CREATE VIRTUAL TABLE tasks_fts USING fts5 (title, description, content = 'tasks', content_rowid = 'id', tokenize = 'porter unicode61');

		CREATE TRIGGER tasks_fts_insert AFTER INSERT ON tasks BEGIN
			INSERT INTO tasks_fts (rowid, title, description) VALUES (new.id, new.title, new.description);
		END;

		CREATE TRIGGER tasks_fts_update AFTER UPDATE OF title, description ON tasks BEGIN
			INSERT INTO tasks_fts (tasks_fts, rowid, title, description) VALUES ('delete', old.id, old.title, old.description);
			INSERT INTO tasks_fts (rowid, title, description) VALUES (new.id, new.title, new.description);
		END;

		CREATE VIRTUAL TABLE entries_fts USING fts5 (body, content = 'entries', content_rowid = 'id', tokenize = 'porter unicode61');

		CREATE TRIGGER entries_fts_insert AFTER INSERT ON entries BEGIN
			INSERT INTO entries_fts (rowid, body) VALUES (new.id, new.body);
		END;
		""",
		"""
		ALTER TABLE tasks ADD COLUMN design TEXT NOT NULL DEFAULT '';
		ALTER TABLE tasks ADD COLUMN summary TEXT NOT NULL DEFAULT '';

		DROP TRIGGER tasks_fts_insert;
		DROP TRIGGER tasks_fts_update;
		DROP TABLE tasks_fts;

		CREATE VIRTUAL TABLE tasks_fts USING fts5 (title, description, design, summary, content = 'tasks', content_rowid = 'id', tokenize = 'porter unicode61');

		CREATE TRIGGER tasks_fts_insert AFTER INSERT ON tasks BEGIN
			INSERT INTO tasks_fts (rowid, title, description, design, summary) VALUES (new.id, new.title, new.description, new.design, new.summary);
		END;

		CREATE TRIGGER tasks_fts_update AFTER UPDATE OF title, description, design, summary ON tasks BEGIN
			INSERT INTO tasks_fts (tasks_fts, rowid, title, description, design, summary) VALUES ('delete', old.id, old.title, old.description, old.design, old.summary);
			INSERT INTO tasks_fts (rowid, title, description, design, summary) VALUES (new.id, new.title, new.description, new.design, new.summary);
		END;

		INSERT INTO tasks_fts (tasks_fts) VALUES ('rebuild');
		""",
		"""
		ALTER TABLE tasks ADD COLUMN session TEXT NOT NULL DEFAULT '';
		""",
		"""
		CREATE TABLE project_aliases (
			key TEXT PRIMARY KEY,
			project_id INTEGER NOT NULL REFERENCES projects (id)
		);
		""",
		"""
		CREATE TABLE regions (
			id INTEGER PRIMARY KEY,
			project_id INTEGER NOT NULL REFERENCES projects (id),
			name TEXT NOT NULL,
			description TEXT NOT NULL DEFAULT '',
			position INTEGER NOT NULL,
			created_at TEXT NOT NULL
		);
		CREATE UNIQUE INDEX regions_name ON regions (project_id, name COLLATE NOCASE);
		ALTER TABLE tasks ADD COLUMN region_id INTEGER REFERENCES regions (id);
		"""
	];

	internal static IReadOnlyList<string> Migrations => _migrations;

	private readonly string _connectionString;

	public Database(string path)
	{
		FilePath = Path.GetFullPath(path);
		Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
		_connectionString = new SqliteConnectionStringBuilder { DataSource = FilePath, ForeignKeys = true, DefaultTimeout = 30 }.ToString();
		using var connection = Open();
		new Sql(connection).Execute("PRAGMA journal_mode = WAL");
		Migrate(connection);
	}

	public string FilePath { get; }

	public SqliteConnection Open()
	{
		var connection = new SqliteConnection(_connectionString);
		connection.Open();
		return connection;
	}

	private static void Migrate(SqliteConnection connection)
	{
		using var transaction = connection.BeginTransaction();
		var sql = new Sql(connection, transaction);
		var version = sql.Scalar("PRAGMA user_version");
		if (version > _migrations.Length)
			throw new TaskixException($"This database uses schema {version}, which is newer than this version of Taskix supports.");
		for (var i = (int)version; i < _migrations.Length; i++)
			sql.Execute(_migrations[i]);
		sql.Execute($"PRAGMA user_version = {_migrations.Length}");
		transaction.Commit();
	}
}
