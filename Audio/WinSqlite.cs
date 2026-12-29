using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WaveBenchPro;

/// <summary>Minimal read-only SQLite reader backed by Windows built-in winsqlite3.dll (zero external dependencies).</summary>
internal sealed class WinSqliteReader : IDisposable
{
    private const int SQLITE_OK = 0;
    private const int SQLITE_ROW = 100;
    private const int SQLITE_DONE = 101;
    private const int SQLITE_OPEN_READONLY = 0x00000001;
    private const int SQLITE_OPEN_NOMUTEX = 0x00008000;

    private IntPtr db;

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int sqlite3_open_v2(byte[] filenameUtf8, out IntPtr ppDb, int flags, IntPtr zVfs);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int sqlite3_close(IntPtr db);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int sqlite3_prepare_v2(IntPtr db, byte[] zSqlUtf8, int nByte, out IntPtr ppStmt, IntPtr pzTail);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int sqlite3_step(IntPtr pStmt);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int sqlite3_finalize(IntPtr pStmt);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int sqlite3_column_count(IntPtr pStmt);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern IntPtr sqlite3_column_name(IntPtr pStmt, int iCol);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern IntPtr sqlite3_column_text(IntPtr pStmt, int iCol);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int sqlite3_column_bytes(IntPtr pStmt, int iCol);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern IntPtr sqlite3_errmsg(IntPtr db);

    private WinSqliteReader(IntPtr db) => this.db = db;

    public static WinSqliteReader OpenReadOnly(string path)
    {
        var pathBytes = ToUtf8Z(path);
        var rc = sqlite3_open_v2(pathBytes, out var handle, SQLITE_OPEN_READONLY | SQLITE_OPEN_NOMUTEX, IntPtr.Zero);
        if (rc != SQLITE_OK)
        {
            var err = handle != IntPtr.Zero ? ReadUtf8Z(sqlite3_errmsg(handle)) : $"rc={rc}";
            if (handle != IntPtr.Zero) _ = sqlite3_close(handle);
            throw new IOException($"Failed to open SQLite database '{path}': {err}");
        }
        return new WinSqliteReader(handle);
    }

    public List<string[]> Query(string sql, out string[] columnNames)
    {
        var sqlBytes = ToUtf8Z(sql);
        var rc = sqlite3_prepare_v2(db, sqlBytes, sqlBytes.Length, out var stmt, IntPtr.Zero);
        if (rc != SQLITE_OK)
            throw new InvalidOperationException($"SQLite prepare failed: {ReadUtf8Z(sqlite3_errmsg(db))}");

        try
        {
            var colCount = sqlite3_column_count(stmt);
            columnNames = new string[colCount];
            for (var i = 0; i < colCount; i++)
                columnNames[i] = ReadUtf8Z(sqlite3_column_name(stmt, i));

            var rows = new List<string[]>();
            while (true)
            {
                var step = sqlite3_step(stmt);
                if (step == SQLITE_DONE) break;
                if (step != SQLITE_ROW)
                    throw new InvalidOperationException($"SQLite step failed ({step}): {ReadUtf8Z(sqlite3_errmsg(db))}");

                var row = new string[colCount];
                for (var i = 0; i < colCount; i++)
                {
                    var ptr = sqlite3_column_text(stmt, i);
                    if (ptr == IntPtr.Zero)
                    {
                        row[i] = string.Empty;
                        continue;
                    }
                    var len = sqlite3_column_bytes(stmt, i);
                    row[i] = len <= 0 ? string.Empty : Marshal.PtrToStringUTF8(ptr, len);
                }
                rows.Add(row);
            }
            return rows;
        }
        finally
        {
            _ = sqlite3_finalize(stmt);
        }
    }

    public void Dispose()
    {
        if (db == IntPtr.Zero) return;
        _ = sqlite3_close(db);
        db = IntPtr.Zero;
    }

    private static byte[] ToUtf8Z(string s)
    {
        var len = Encoding.UTF8.GetByteCount(s);
        var buf = new byte[len + 1];
        Encoding.UTF8.GetBytes(s, buf);
        return buf;
    }

    private static string ReadUtf8Z(IntPtr ptr) =>
        ptr == IntPtr.Zero ? string.Empty : (Marshal.PtrToStringUTF8(ptr) ?? string.Empty);
}