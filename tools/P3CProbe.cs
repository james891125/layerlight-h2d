using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// Standalone, read-only P3C LAN-MQTT compatibility probe.
// It uses PrinterLink's existing verified TLS + MQTT implementation.
// IMPORTANT: Only field names, field types and a small numeric allowlist are printed.
// No raw MQTT JSON, serial number, IP address or access code is logged.
namespace LayerLight
{
    internal static class P3CProbe
    {
        static readonly object OutputLock = new object();
        static readonly HashSet<string> SeenPaths = new HashSet<string>(StringComparer.Ordinal);
        static readonly Regex SafeFieldName = new Regex(@"^[a-zA-Z_][a-zA-Z0-9_]{0,49}$", RegexOptions.Compiled);
        static readonly Regex SafeState = new Regex(@"^[A-Z_]{1,24}$", RegexOptions.Compiled);
        static readonly string[] NumericFields = {
            "mc_percent", "layer_num", "total_layer_num", "mc_remaining_time",
            "nozzle_temper", "nozzle_target_temper", "bed_temper", "bed_target_temper",
            "chamber_temper", "stg_cur", "spd_lvl"
        };
        static int ReportCount;
        static string LastState = "";
        const int MaxPaths = 280;

        static void Say(string value)
        {
            lock (OutputLock)
                Console.WriteLine(value);
        }

        static string TypeOf(object value)
        {
            if (value == null) return "null";
            var map = value as Dictionary<string, object>;
            if (map != null) return "object";
            var array = value as object[];
            if (array != null) return "array[" + array.Length.ToString(CultureInfo.InvariantCulture) + "]";
            if (value is bool) return "boolean";
            if (value is string) return "string";
            return "number";
        }

        // Inspect JSON schema only. Never print values from unknown fields.
        static void Shape(string path, object value, int depth)
        {
            if (depth > 7 || SeenPaths.Count >= MaxPaths) return;
            var map = value as Dictionary<string, object>;
            if (map != null)
            {
                foreach (var item in map)
                {
                    if (!SafeFieldName.IsMatch(item.Key)) continue;
                    string child = path + "." + item.Key;
                    if (SeenPaths.Add(child))
                        Say("FIELD " + child + " : " + TypeOf(item.Value));
                    if (SeenPaths.Count >= MaxPaths) break;
                    if (item.Value is Dictionary<string, object> || item.Value is object[])
                        Shape(child, item.Value, depth + 1);
                }
                return;
            }
            var array = value as object[];
            if (array != null && array.Length > 0)
            {
                Shape(path + "[]", array[0], depth + 1);
                if (array.Length > 1)
                    Shape(path + "[]", array[array.Length - 1], depth + 1);
            }
        }

        static string SafeMetric(Dictionary<string, object> print, string field)
        {
            object value;
            if (!print.TryGetValue(field, out value) || value == null) return null;
            double number;
            if (!double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                                 NumberStyles.Float, CultureInfo.InvariantCulture, out number) ||
                double.IsNaN(number) || double.IsInfinity(number) ||
                number < -1 || number > 100000000)
                return null;
            return field + "=" + number.ToString("0.##", CultureInfo.InvariantCulture);
        }

        static void Report(Dictionary<string, object> print)
        {
            if (print == null) return;
            ReportCount++;

            // Emit only new paths. An idle snapshot and a printing/tool-change
            // report may expose different fields; both are useful.
            Shape("print", print, 0);

            string state = null;
            object rawState;
            if (print.TryGetValue("gcode_state", out rawState) && rawState is string)
            {
                string value = (string)rawState;
                if (SafeState.IsMatch(value)) state = value;
            }

            bool stateChanged = state != null && state != LastState;
            if (state != null) LastState = state;
            if (ReportCount == 1 || stateChanged || ReportCount % 10 == 0)
            {
                var parts = new List<string>();
                if (state != null) parts.Add("gcode_state=" + state);
                foreach (string key in NumericFields)
                {
                    string metric = SafeMetric(print, key);
                    if (metric != null) parts.Add(metric);
                }
                if (parts.Count > 0)
                    Say("METRIC #" + ReportCount.ToString(CultureInfo.InvariantCulture) +
                        " " + string.Join(" ", parts.ToArray()));
                else if (ReportCount == 1)
                    Say("已收到訊息，但沒有標準列印進度欄位。請保留 FIELD 紀錄供比對。");
            }
        }

        static string ReadCode()
        {
            var value = new StringBuilder();
            while (true)
            {
                ConsoleKeyInfo key = Console.ReadKey(true);
                if (key.Key == ConsoleKey.Enter)
                {
                    Console.WriteLine();
                    return value.ToString();
                }
                if (key.Key == ConsoleKey.Backspace)
                {
                    if (value.Length > 0) value.Length--;
                    continue;
                }
                if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar);
            }
        }

        internal static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Say("LayerLight P3C Probe - read-only LAN MQTT");
            Say("憑證依原專案驗證；不會傳送列印、溫度或機械控制指令。");
            Say("只輸出欄位名稱、資料型態及基本數值，不輸出帳號、序號或連線密鑰。");
            Console.Write("請在本機輸入 P3C IPv4（不會顯示於診斷紀錄）：");
            string host = (Console.ReadLine() ?? "").Trim();
            IPAddress address;
            if (!IPAddress.TryParse(host, out address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            {
                Say("IP 格式不正確。");
                return 2;
            }
            Console.Write("請輸入 LAN Access Code（隱藏輸入，不儲存）：");
            string code = ReadCode();
            if (string.IsNullOrEmpty(code))
            {
                Say("沒有輸入存取碼。");
                return 2;
            }

            try
            {
                using (var cancel = new CancellationTokenSource())
                {
                    var link = new PrinterLink(host, "", code,
                        delegate(string message) { Say("CONNECTION " + message); },
                        Report, null, 8883,
                        delegate(string serial) { Say("CONNECTION TLS 憑證與印表機身分已驗證。"); });

                    Task task = link.Run(cancel.Token);
                    Say("開始監聽。請保持此視窗開啟，必要時開始正常列印或換頭。");
                    Say("完成擷取後按 Enter 停止。");
                    Console.ReadLine();
                    cancel.Cancel();
                    try { task.GetAwaiter().GetResult(); }
                    catch (OperationCanceledException) { }
                }
                Say("已停止。請分享 FIELD、METRIC、CONNECTION 紀錄，不要分享原始封包或設定檔。");
                return 0;
            }
            catch (Exception ex)
            {
                // Exception messages from network libraries can contain hosts.
                // Show only the exception type to avoid leaking connection info.
                Say("診斷程式無法啟動：" + ex.GetType().Name);
                return 1;
            }
        }
    }
}
