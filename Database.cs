using System;
using System.IO;
using System.Text;
using System.Net;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Net.Sockets;

static partial class Stock
{
    // Подключение встроенной в Windows библиотеки SQLite.
    const string lib="winsqlite3.dll";
    [DllImport(lib,CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int sqlite3_open16(string filename,out IntPtr db);
    [DllImport(lib,CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int len,out IntPtr stmt,IntPtr tail);
    [DllImport(lib)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(lib)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(lib)] static extern int sqlite3_column_count(IntPtr stmt);
    [DllImport(lib)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int i);
    [DllImport(lib)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    [DllImport(lib,CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int sqlite3_bind_text16(IntPtr stmt,int i,string v,int n,IntPtr d);
    static IntPtr db;

    static Exception DatabaseError()
    {
        return new InvalidOperationException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
    }

    static List<string[]> Query(string sql, params string[] args)
    {
        IntPtr stmt;
        if (sqlite3_prepare16_v2(db, sql, -1, out stmt, IntPtr.Zero) != 0)
            throw DatabaseError();
        try
        {
            for (int i = 0; i < args.Length; i++)
                if (sqlite3_bind_text16(stmt, i+1, args[i], -1, new IntPtr(-1)) != 0)
                    throw DatabaseError();

            var rows = new List<string[]>();
            int columns = sqlite3_column_count(stmt), status;
            while ((status = sqlite3_step(stmt)) == 100) // SQLITE_ROW
            {
                var row = new string[columns];
                for (int i = 0; i < columns; i++)
                    row[i] = Marshal.PtrToStringUni(sqlite3_column_text16(stmt, i));
                rows.Add(row);
            }
            if (status != 101) throw DatabaseError(); // SQLITE_DONE
            return rows;
        }
        finally { sqlite3_finalize(stmt); }
    }

    static void Transaction(Action action, bool write = true)
    {
        Query(write ? "BEGIN IMMEDIATE" : "BEGIN");
        try
        {
            action();
            Query("COMMIT");
        }
        catch
        {
            Query("ROLLBACK");
            throw;
        }
    }

    static void Init()
    {
        if (sqlite3_open16("stock.db", out db) != 0)
            throw new IOException("Нет доступа к stock.db");
        Query("PRAGMA foreign_keys=ON");
        Query("PRAGMA busy_timeout=3000");
        Transaction(delegate
        {
            Query("CREATE TABLE IF NOT EXISTS goods(id INTEGER PRIMARY KEY,sku TEXT UNIQUE NOT NULL,name TEXT NOT NULL,category TEXT NOT NULL,price INTEGER CHECK(price>=0),minimum INTEGER CHECK(minimum>=0))");
            Query("CREATE TABLE IF NOT EXISTS moves(id INTEGER PRIMARY KEY,product INTEGER NOT NULL REFERENCES goods(id),delta INTEGER NOT NULL CHECK(delta<>0),note TEXT,created TEXT DEFAULT (datetime('now','localtime')))");
            Query("CREATE INDEX IF NOT EXISTS idx_product ON moves(product)");
            Query("CREATE VIEW IF NOT EXISTS balance AS SELECT g.*,coalesce(sum(m.delta),0) qty FROM goods g LEFT JOIN moves m ON g.id=m.product GROUP BY g.id");
            if (Query("SELECT id FROM goods LIMIT 1").Count == 0) Seed();
        });
    }

    static void Seed()
    {
        int number = 1001;
        foreach (string row in new[] {
            "Кофе Бразилия, 250 г|Напитки|690|12|48",
            "Чай Эрл Грей, 100 г|Напитки|320|10|7",
            "Молоко 3,2%, 1 л|Молочные продукты|109|18|32",
            "Шоколад тёмный, 90 г|Сладости|175|8|0",
            "Рис жасмин, 500 г|Бакалея|215|10|26",
            "Мёд цветочный, 350 г|Сладости|470|6|5",
            "Паста пенне, 450 г|Бакалея|139|10|34",
            "Сок яблочный, 1 л|Напитки|155|12|23",
            "Масло сливочное, 180 г|Молочные продукты|249|8|16"
        })
        {
            var a = row.Split('|');
            Query("INSERT INTO goods(sku,name,category,price,minimum) VALUES(?,?,?,?*100,?)",
                "RT-" + number++, a[0], a[1], a[2], a[3]);
            if (a[4] != "0")
                Query("INSERT INTO moves(product,delta,note,created) VALUES(last_insert_rowid(),?,'Начальный остаток',?)", a[4], Timestamp());
        }
    }

}
