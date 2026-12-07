using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace LayerLight
{
    internal sealed class Telemetry
    {
        internal string State = "", Name = "", JobId = "", File = "";
        internal int Layer = -1, Total = -1, Percent = -1, Minutes = -1, Stage = -1, Active = -1;
        internal int Left = -1, Right = -1, Bed = -1;
        internal DateTime Updated;

        static Dictionary<string, object> Child(Dictionary<string, object> data, string key)
        {
            object value;
            return data != null && data.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        }
        static string Value(Dictionary<string, object> data, string key)
        {
            object value;
            return data != null && data.TryGetValue(key, out value) && value != null
                ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }
        static int Number(Dictionary<string, object> data, string key, int prior)
        {
            double number;
            return double.TryParse(Value(data,key), NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                && number >= -1 && number <= int.MaxValue ? (int)number : prior;
        }
        internal static Dictionary<string, object> Parse(string json)
        {
            var root = new JavaScriptSerializer {MaxJsonLength=2097152}.DeserializeObject(json) as Dictionary<string,object>;
            return Child(root,"print");
        }
        internal bool Apply(Dictionary<string, object> p)
        {
            if (p == null || !(p.ContainsKey("gcode_state") || p.ContainsKey("layer_num") || p.ContainsKey("mc_percent")
                || p.ContainsKey("device") || p.ContainsKey("stg_cur") || p.ContainsKey("stage") || p.ContainsKey("mc_remaining_time")
                || p.ContainsKey("total_layer_num") || p.ContainsKey("bed_temper") || p.ContainsKey("subtask_name")
                || p.ContainsKey("subtask_id") || p.ContainsKey("gcode_file"))) return false;
            string next = Value(p,"gcode_state"), id = Value(p,"subtask_id"), file = Value(p,"gcode_file"), name = Value(p,"subtask_name");
            bool starting = (State=="IDLE" || State=="FINISH" || State=="FAILED") &&
                (next=="RUNNING" || next=="PREPARE" || next=="SLICING" || next=="PAUSE");
            bool changed = (!string.IsNullOrEmpty(id) && id!="0" && JobId!="" && JobId!="0" && id!=JobId)
                || (!string.IsNullOrEmpty(file) && File!="" && file!=File)
                || (!string.IsNullOrEmpty(name) && Name!="" && name!=Name);
            if (starting || changed || next=="IDLE")
            {
                Layer=Total=Percent=Minutes=Stage=-1;
                Name=JobId=File="";
            }
            State=next ?? State;
            JobId=id ?? JobId; File=file ?? File; Name=name ?? Name;
            Layer=Number(p,"layer_num",Layer); Total=Number(p,"total_layer_num",Total);
            Percent=Number(p,"mc_percent",Percent); Minutes=Number(p,"mc_remaining_time",Minutes);
            Stage=Number(p,"stg_cur",Number(Child(p,"stage"),"_id",Stage));
            var device=Child(p,"device");
            var extruder=Child(device,"extruder");
            int bits=Number(extruder,"state",-1);
            if (bits>=0) Active=(bits>>4)&15;
            object sensors;
            if (extruder!=null && extruder.TryGetValue("info",out sensors) && sensors is object[])
            {
                foreach (var value in (object[])sensors)
                {
                    var sensor=value as Dictionary<string,object>;
                    int packed=Number(sensor,"temp",-1), index=Number(sensor,"id",-1);
                    if (packed<0) continue;
                    if (index==0) Right=packed&65535;
                    if (index==1) Left=packed&65535;
                }
            }
            int bed=Number(Child(Child(device,"bed"),"info"),"temp",Number(device,"bed_temp",-1));
            Bed=bed>=0 ? bed&65535 : Number(p,"bed_temper",Bed);
            Updated=DateTime.Now;
            return true;
        }
        internal string StageName
        {
            get
            {
                switch(Stage)
                {
                    case 1:return "平台調平中";
                    case 2:return "熱床加熱中";
                    case 4:return "正在換料";
                    case 5: case 16: case 30:return "已暫停";
                    case 6:return "等待補料";
                    case 7:return "噴嘴加熱中";
                    case 8:case 19:return "擠出校正中";
                    case 9:return "掃描平台";
                    case 10:return "檢查首層";
                    case 13:return "噴頭歸位中";
                    case 14:return "清潔噴嘴中";
                    case 22:return "正在退料";
                    case 24:return "正在進料";
                    case 33:return "切料器異常";
                    case 35:return "噴嘴堵塞";
                    default:return "";
                }
            }
        }
        internal string Label
        {
            get
            {
                switch(State)
                {
                    case "FINISH":return "列印完成";
                    case "IDLE":return "待機中";
                    case "FAILED":return "列印已中止";
                    case "PAUSE":return StageName=="" ? "已暫停" : StageName;
                    case "SLICING":return "切片中";
                    case "PREPARE":return StageName=="" ? "準備中" : StageName;
                    case "RUNNING":
                        if (Active==15 && (Stage==0 || Stage==255 || Stage<0)) return "切換噴嘴中";
                        if (StageName!="") return StageName;
                        return Stage==0 || Stage==255 || Stage<0 ? "列印中" : "執行階段 " + Stage;
                    default:return State=="" ? "等待機器資料" : "狀態：" + State;
                }
            }
        }
        internal bool Printing { get { return State=="RUNNING" && Label=="列印中"; } }
        internal bool HasJob { get { return State!="" && State!="IDLE"; } }
        internal double Height
        {
            get { return !HasJob ? 0 : State=="FINISH" ? 1 : Total>0 && Layer>0 ? Math.Min(1,(double)Layer/Total) : 0; }
        }
        internal string Remaining
        {
            get
            {
                if (!HasJob || Minutes<0) return "—";
                if (Minutes==0) return State=="FINISH" ? "0 分" : "不到 1 分";
                return Minutes<60 ? Minutes+" 分" : Minutes/60+" 小時 "+Minutes%60+" 分";
            }
        }
    }
}
