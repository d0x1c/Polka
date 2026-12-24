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
    static byte[] page, styles, script;
    static void Main(string[] args)
    {
        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
        page = File.ReadAllBytes("index.html");
        styles = File.ReadAllBytes("style.css");
        script = File.ReadAllBytes("app.js");
        Init();
        var server = new TcpListener(IPAddress.Loopback, 8788);
        string url = "http://127.0.0.1:8788/";
        server.Start();
        Console.WriteLine(url + "   Ctrl+C для остановки");
        if (args.Length == 0)
            try { System.Diagnostics.Process.Start(url); }
            catch (Exception) { Console.WriteLine("Откройте адрес вручную в браузере."); }
        while (true)
        {
            var client = server.AcceptTcpClient();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { Serve(client); });
        }
    }

    static string ReadHeaders(Stream stream)
    {
        var bytes = new byte[16384];
        for (int i = 0; i < bytes.Length; i++)
        {
            int c = stream.ReadByte();
            if (c < 0) throw new EndOfStreamException();
            bytes[i] = (byte)c;
            if (i >= 3 && c == 10 && bytes[i-1] == 13 && bytes[i-2] == 10 && bytes[i-3] == 13)
                return Encoding.ASCII.GetString(bytes, 0, i + 1);
        }
        throw new ArgumentException("Слишком большой заголовок");
    }

    static string ReadBody(Stream stream, Dictionary<string,string> headers)
    {
        int length;
        string token, size;
        if (!headers.TryGetValue("X-Stock", out token) || token != "1"
            || !headers.TryGetValue("Content-Length", out size) || !int.TryParse(size, out length)
            || length < 1 || length > 8192 || headers.ContainsKey("Transfer-Encoding"))
            throw new ArgumentException("Проверьте параметры запроса");
        var bytes = new byte[length];
        int count;
        for (int i = 0; i < length; i += count)
        {
            count = stream.Read(bytes, i, length - i);
            if (count == 0) throw new EndOfStreamException();
        }
        return Encoding.UTF8.GetString(bytes);
    }

    static void Respond(Stream stream, string status, string mime, byte[] content)
    {
        var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + status +
            "\r\nConnection: close\r\nCache-Control: no-store\r\nContent-Type: " +
            mime + "; charset=utf-8\r\nContent-Length: " + content.Length + "\r\n\r\n");
        stream.Write(head, 0, head.Length);
        stream.Write(content, 0, content.Length);
    }

    static void Error(Stream stream, string status, string message)
    {
        string json = new JavaScriptSerializer().Serialize(new { error = message });
        Respond(stream, status, "application/json", Encoding.UTF8.GetBytes(json));
    }

    static void Handle(Stream stream)
    {
        string[] lines = ReadHeaders(stream).Split('\n');
        string[] parts = lines[0].Trim().Split(' ');
        var headers = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines)
        {
            int colon = line.IndexOf(':');
            if (colon > 0) headers.Add(line.Substring(0, colon), line.Substring(colon + 1).Trim());
        }
        string host;
        if (parts.Length != 3 || !headers.TryGetValue("Host", out host) || host != "127.0.0.1:8788")
            throw new ArgumentException("Неверный адрес");
        if (parts[0] != "GET" && parts[0] != "POST")
            Error(stream, "405 Method Not Allowed", "Метод не поддерживается");
        else if (parts[1] == "/style.css")
            Respond(stream, "200 OK", "text/css", styles);
        else if (parts[1] == "/app.js")
            Respond(stream, "200 OK", "text/javascript", script);
        else if (parts[1] == "/api")
        {
            string body = parts[0] == "POST" ? ReadBody(stream, headers) : null;
            Respond(stream, "200 OK", "application/json", Api(body));
        }
        else if (parts[0] == "GET" && (parts[1] == "/" || parts[1] == "/index.html"))
            Respond(stream, "200 OK", "text/html", page);
        else
            Error(stream, "404 Not Found", "Страница не найдена");
    }

    static void Serve(TcpClient client)
    {
        using (client)
        try
        {
            client.ReceiveTimeout = client.SendTimeout = 5000;
            using (var stream = new BufferedStream(client.GetStream(), 8192))
            {
                try { Handle(stream); }
                catch (ArgumentException e) { Error(stream, "400 Bad Request", e.Message); }
                catch (InvalidOperationException e)
                {
                    Console.WriteLine(e.Message);
                    Error(stream, "500 Internal Server Error", "Ошибка работы с базой данных");
                }
            }
        }
        catch (IOException) { }
        catch (Exception e) { Console.WriteLine(e.Message); }
    }
}





