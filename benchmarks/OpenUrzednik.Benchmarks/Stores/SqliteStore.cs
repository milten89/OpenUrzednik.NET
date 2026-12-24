using System.Globalization;
using System.Text;

using Microsoft.Data.Sqlite;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Stores;

/// <summary>
/// The SQLite store of question 2: one <c>WITHOUT ROWID</c> table per list with the hash as a <c>BLOB</c> primary key, opened read-only
/// with prepared commands (Microsoft.Data.Sqlite with its bundled native SQLite). The batch asks all candidates of a list in one
/// <c>IN (…)</c> query.
/// </summary>
internal sealed class SqliteStore : IHashStore
{
    private readonly string _path;
    private readonly SqliteConnection _connection;
    private readonly Lookup _active;
    private readonly Lookup _exempt;

    internal SqliteStore(string path)
    {
        if (!File.Exists(path))
            throw new InvalidOperationException($"{path} is missing: run prepare again.");

        _path = path;
        _connection = new SqliteConnection(ConnectionString(path, SqliteOpenMode.ReadOnly));
        _connection.Open();
        _active = new Lookup(_connection, "active");
        _exempt = new Lookup(_connection, "exempt");
    }

    public long SizeInBytes => new FileInfo(_path).Length;

    internal static string ConnectionString(string path, SqliteOpenMode mode)
        => new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString();

    public WhiteListFlatFileList Find(in WhiteListFlatFileHash hash)
    {
        if (_active.Contains(hash))
            return WhiteListFlatFileList.Active;
        if (_exempt.Contains(hash))
            return WhiteListFlatFileList.Exempt;
        return WhiteListFlatFileList.None;
    }

    public int FindFirst(ReadOnlySpan<WhiteListFlatFileHash> candidates, out WhiteListFlatFileList list)
    {
        var active = _active.FirstOf(candidates);
        var exempt = _exempt.FirstOf(candidates);
        if (active >= 0 && (exempt < 0 || active <= exempt))
        {
            list = WhiteListFlatFileList.Active;
            return active;
        }

        list = exempt >= 0 ? WhiteListFlatFileList.Exempt : WhiteListFlatFileList.None;
        return exempt;
    }

    public void Dispose()
    {
        _active.Dispose();
        _exempt.Dispose();
        _connection.Dispose();
    }

    /// <summary>The prepared commands of one table, with their parameters' buffers reused from call to call.</summary>
    private sealed class Lookup : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly string _table;
        private readonly SqliteCommand _one;
        private readonly byte[] _oneValue = new byte[WhiteListFlatFileHash.Size];
        private readonly byte[] _row = new byte[WhiteListFlatFileHash.Size];
        private SqliteCommand? _batch;
        private byte[][] _batchValues = [];

        internal Lookup(SqliteConnection connection, string table)
        {
            _connection = connection;
            _table = table;
            _one = connection.CreateCommand();
            _one.CommandText = "SELECT 1 FROM " + table + " WHERE h = $h";
            _one.Parameters.Add("$h", SqliteType.Blob).Value = _oneValue;
            _one.Prepare();
        }

        internal bool Contains(in WhiteListFlatFileHash hash)
        {
            hash.CopyTo(_oneValue);
            using var reader = _one.ExecuteReader();
            return reader.Read();
        }

        // The position of the first candidate the table holds, or -1.
        internal int FirstOf(ReadOnlySpan<WhiteListFlatFileHash> candidates)
        {
#pragma warning disable IDISP001 // Batch returns the cached command, which _batch owns.
            var command = Batch(candidates.Length);
#pragma warning restore IDISP001
            for (var i = 0; i < candidates.Length; i++)
                candidates[i].CopyTo(_batchValues[i]);

            var first = -1;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                reader.GetBytes(0, 0, _row, 0, _row.Length);
                for (var i = 0; i < candidates.Length; i++)
                {
                    if (_row.AsSpan().SequenceEqual(_batchValues[i]) && (first < 0 || i < first))
                        first = i;
                }
            }

            return first;
        }

        public void Dispose()
        {
            _one.Dispose();
            _batch?.Dispose();
        }

        private SqliteCommand Batch(int count)
        {
            if (_batch is not null && _batchValues.Length == count)
                return _batch;

            _batch?.Dispose();
            var text = new StringBuilder("SELECT h FROM ").Append(_table).Append(" WHERE h IN (");
            var command = _connection.CreateCommand();
            _batchValues = new byte[count][];
            for (var i = 0; i < count; i++)
            {
                var name = "$p" + i.ToString(CultureInfo.InvariantCulture);
                text.Append(i == 0 ? "" : ",").Append(name);
                _batchValues[i] = new byte[WhiteListFlatFileHash.Size];
                command.Parameters.Add(name, SqliteType.Blob).Value = _batchValues[i];
            }

            command.CommandText = text.Append(')').ToString();
            command.Prepare();
            _batch = command;
            return command;
        }
    }
}

/// <summary>Builds the SQLite image of a day from the binary day file, through the package's reader (the import of question 2).</summary>
internal static class SqliteImage
{
    internal static async Task BuildAsync(DayFile day, string path)
    {
        PathUtil.DeleteQuietly(path);
        using var connection = new SqliteConnection(SqliteStore.ConnectionString(path, SqliteOpenMode.ReadWriteCreate));
        connection.Open();
        Execute(connection, "PRAGMA journal_mode = OFF; PRAGMA synchronous = OFF;");
        Execute(connection, "CREATE TABLE active (h BLOB NOT NULL PRIMARY KEY) WITHOUT ROWID; CREATE TABLE exempt (h BLOB NOT NULL PRIMARY KEY) WITHOUT ROWID;");
        using (var transaction = connection.BeginTransaction())
        {
            await InsertAsync(connection, transaction, day, WhiteListFlatFileList.Active, "active").ConfigureAwait(false);
            await InsertAsync(connection, transaction, day, WhiteListFlatFileList.Exempt, "exempt").ConfigureAwait(false);
            transaction.Commit();
        }

        connection.Close();
    }

    private static async Task InsertAsync(SqliteConnection connection, SqliteTransaction transaction, DayFile day, WhiteListFlatFileList list, string table)
    {
        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO " + table + " (h) VALUES ($h)";
        var value = new byte[WhiteListFlatFileHash.Size];
        insert.Parameters.Add("$h", SqliteType.Blob).Value = value;
        insert.Prepare();

        using var reader = day.OpenReader(list);
        var batch = new WhiteListFlatFileHash[4096];
        int read;
        while ((read = await reader.ReadAsync(batch).ConfigureAwait(false)) != 0)
        {
            for (var i = 0; i < read; i++)
            {
                batch[i].CopyTo(value);
                insert.ExecuteNonQuery();
            }
        }
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
