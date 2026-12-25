// Grok через установленную программу Grok (grok.exe) и аккаунт, в который вошёл пользователь.
// Общение идёт строками JSON (протокол ACP): так помещаются и длинные вопросы, и снимки.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NeoRing
{
    static class Grok
    {
        static readonly string Home = Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? "", ".grok");
        // Без инструментов: Grok только отвечает текстом. Пустой список он понимает как «все инструменты», поэтому один оставлен и тут же убран.
        const string Profile = "---\nname: neoring\ndescription: Answers with text only\nprompt_mode: full\ntools: todo_write\ndisallowedTools: todo_write, search_tool, use_tool\nmcpInheritance: none\npermissionMode: dontAsk\n---\n\n";
        const string Limits = "\n\nУ тебя нет инструментов: ты не можешь открывать файлы, сайты и запускать команды. Не обещай это сделать, сразу отвечай по существу тем, что знаешь и видишь в сообщении.\n";
        static readonly System.Web.Script.Serialization.JavaScriptSerializer Json = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static string Exe()
        {
            string p = Path.Combine(Home, @"bin\grok.exe");
            if (File.Exists(p)) return p;
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                try { p = Path.Combine(d.Trim().Trim('"'), "grok.exe"); if (File.Exists(p)) return p; } catch (ArgumentException) { }
            return null;
        }
        static Dictionary<string, object> Map(object o, string key) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(key, out v) ? v as Dictionary<string, object> : null; }
        static string Str(object o, string key) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(key, out v) && v != null ? v.ToString() : ""; }

        public static Ai.Result Ask(ProcessStartInfo si, string prompt, Action<Process> started, string rules, List<Ai.Part> files)
        {
            // Своя папка на каждый вопрос: в ней нет чужих файлов, и историю этого разговора потом легко убрать целиком.
            string dir = Path.Combine(Path.GetTempPath(), "NeoRing-" + Guid.NewGuid().ToString("N")), session = "";
            Directory.CreateDirectory(dir);
            string profile = Path.Combine(dir, "neoring.md"); File.WriteAllText(profile, Profile + rules + Limits, new UTF8Encoding(false));
            si.WorkingDirectory = dir; si.Arguments = "agent --no-leader --agent-profile \"" + profile + "\" stdio";
            var answer = new StringBuilder(); string error = null; bool done = false, late = false;
            try
            {
                using (var p = Process.Start(si))
                {
                    started(p);
                    var log = p.StandardError.ReadToEndAsync();
                    using (new Timer(delegate { late = true; Kill(p); }, null, 180000, Timeout.Infinite))
                        try
                        {
                            Send(p, 1, "initialize", new { protocolVersion = 1, clientCapabilities = new { fs = new { readTextFile = false, writeTextFile = false }, terminal = false } });
                            string line;
                            while (!done && error == null && (line = p.StandardOutput.ReadLine()) != null)
                            {
                                Dictionary<string, object> m;
                                try { m = Json.DeserializeObject(line) as Dictionary<string, object>; } catch (ArgumentException) { continue; }
                                if (m == null) continue;
                                string method = Str(m, "method"), id = Str(m, "id");
                                if (method.Length > 0)
                                {
                                    var up = Map(Map(m, "params"), "update"); string kind = Str(up, "sessionUpdate");
                                    if (kind == "agent_message_chunk") answer.Append(Str(Map(up, "content"), "text"));
                                    // Второй замок: если инструмент всё же вызван, сразу останавливаемся.
                                    else if (kind == "tool_call" || method == "session/request_permission") error = "Grok попробовал выполнить действие на компьютере, и я его остановила. Попробуйте спросить иначе.";
                                    continue;
                                }
                                if (id == "4") continue; // глубина раздумий необязательна: если модель её не меняет, ответ просто придёт позже
                                if (m.ContainsKey("error")) { error = Str(Map(m, "error"), "message") + " " + Str(Map(m, "error"), "data"); if (error.Trim().Length == 0) error = "неизвестная ошибка"; }
                                else if (id == "1") Send(p, 2, "session/new", new { cwd = dir, mcpServers = new object[0] });
                                else if (id == "2")
                                {
                                    session = Str(Map(m, "result"), "sessionId");
                                    var parts = new List<object> { new { type = "text", text = prompt } };
                                    foreach (var f in files) parts.Add(new { type = "image", mimeType = f.Type, data = Convert.ToBase64String(f.Data) });
                                    Send(p, 4, "session/set_config_option", new { sessionId = session, configId = "reasoning_effort", value = new { value = "medium" } });
                                    Send(p, 3, "session/prompt", new { sessionId = session, prompt = parts });
                                }
                                else if (id == "3") { done = true; string why = Str(Map(m, "result"), "stopReason"); if (why == "refusal") error = "Grok отказался отвечать на это."; }
                            }
                        }
                        catch (IOException) { } // программа завершилась раньше: причина будет в её выводе
                    Kill(p); p.WaitForExit(5000);
                    if (late) return new Ai.Result { Text = "Ответ не пришёл за три минуты. Проверьте интернет и попробуйте ещё раз." };
                    string text = answer.ToString().Trim();
                    if (done && error == null && text.Length > 0) return new Ai.Result { Ok = true, Text = text };
                    string all = ((error ?? "") + "\n" + (log.Wait(2000) ? log.Result : "")).Trim();
                    bool login = Regex.IsMatch(all, "not logged in|sign in|log ?in|authenticat|unauthorized|401", RegexOptions.IgnoreCase);
                    if (all.Length > 400) all = all.Substring(0, 400) + "…";
                    return new Ai.Result { NeedLogin = login, Text = login ? "Нужно войти в аккаунт Grok." : "Grok не смог ответить. " + all };
                }
            }
            finally { string s = session; Task.Run(delegate { Forget(dir, s); }); }
        }
        static void Send(Process p, int id, string method, object what)
        {
            byte[] b = new UTF8Encoding(false).GetBytes(Json.Serialize(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", id }, { "method", method }, { "params", what } }) + "\n");
            p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.BaseStream.Flush();
        }
        static void Kill(Process p) { try { if (!p.HasExited) p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
        // Grok сохраняет разговоры на диск. Вопросы и снимки из NeoRing там не нужны: удаляем только свой разговор и свою временную папку.
        static void Forget(string dir, string session)
        {
            try
            {
                if (Regex.IsMatch(session, @"\A[0-9a-fA-F\-]{36}\z"))
                    using (var p = Process.Start(new ProcessStartInfo(Exe(), "sessions delete " + session) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() })) if (!p.WaitForExit(20000)) Kill(p);
                foreach (string d in new[] { Path.Combine(Home, "sessions", Uri.EscapeDataString(dir)), dir }) if (Directory.Exists(d)) Directory.Delete(d, true);
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { } catch (System.ComponentModel.Win32Exception) { }
        }
    }
}