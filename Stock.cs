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
    static readonly object Gate = new object();
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    static byte[] snapshot;
    static string version;

    sealed class Form
    {
        readonly Dictionary<string,string> fields;
        public Form(string body)
        {
            try { fields = Json.Deserialize<Dictionary<string,string>>(body); }
            catch (Exception) { throw new ArgumentException("Некорректный формат запроса"); }
        }

        public string Text(string key)
        {
            string value;
            if (fields == null || !fields.TryGetValue(key, out value) || string.IsNullOrWhiteSpace(value)
                || value.Trim().Length > 100 || value.IndexOf('\0') >= 0)
                throw new ArgumentException("Проверьте поля формы");
            return value.Trim();
        }

        public int Number(string key)
        {
            int n;
            if (!int.TryParse(Text(key), out n) || n < 0 || n > 1000000)
                throw new ArgumentException("Допустимо целое число от 0 до 1 000 000");
            return n;
        }
    }

    static void Apply(Form form)
    {
        string op = form.Text("op");
        if (op == "new")
        {
            string sku = form.Text("sku").ToUpperInvariant();
            if (Query("SELECT id FROM goods WHERE sku=?", sku).Count != 0)
                throw new ArgumentException("Артикул уже занят");
            Query("INSERT INTO goods(sku,name,category,price,minimum) VALUES(?,?,?,?,?)",
                sku, form.Text("name"), form.Text("category"),
                (form.Number("price") * 100).ToString(), form.Number("minimum").ToString());
            return;
        }

        string id = form.Text("product");
        var rows = Query("SELECT qty FROM balance WHERE id=?", id);
        if (rows.Count == 0) throw new ArgumentException("Товар не найден");
        long qty = long.Parse(rows[0][0]);
        long delta = form.Number("qty");
        string operation;
        // При пересчёте сохраняем разницу между фактом и учётным остатком.
        switch (op)
        {
            case "in": operation = "Приход"; break;
            case "out": operation = "Расход"; delta = -delta; break;
            case "count": operation = "Инвентаризация"; delta -= qty; break;
            default: throw new ArgumentException("Неизвестная операция");
        }
        if (delta == 0) throw new ArgumentException("Остаток не изменился");
        if (qty + delta < 0)
            throw new ArgumentException("Недостаточно товара. Доступно " + qty + " шт.");
        Query("INSERT INTO moves(product,delta,note,created) VALUES(?,?,?,?)",
            id, delta.ToString(), operation + " · " + form.Text("note"), Timestamp());
    }

    static string Timestamp() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture); }
    static byte[] Api(string body)
    {
        lock (Gate)
        {
            if (body != null)
            {
                var form = new Form(body);
                Transaction(delegate { Apply(form); });
                snapshot = null;
            }

            // Повторные GET используют готовый JSON. Внешние записи отслеживает SQLite.
            string current = Query("PRAGMA data_version")[0][0];
            if (snapshot == null || version != current)
            {
                List<string[]> goods = null, history = null;
                Transaction(delegate
                {
                    goods = Query("SELECT * FROM balance ORDER BY id");
                    history = Query("SELECT created,sku,name,delta,note FROM moves " +
                        "JOIN goods ON goods.id=moves.product ORDER BY moves.id DESC");
                }, false);
                snapshot = Encoding.UTF8.GetBytes(Json.Serialize(new { goods, history }));
                version = current;
            }
            return snapshot;
        }
    }

}
