using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LayerLight
{
    internal sealed class PrinterLink
    {
        readonly string host, code;
        string pairedSerial;
        bool announcedPair;
        internal const string DiscoveryFailure="無法自動辨識印表機，請核對 IP 或開啟連線設定查看協助";
        readonly Action<string> onPaired;
        readonly Action<string> status;
        readonly Action<Dictionary<string,object>> report;
        readonly X509Certificate2Collection anchors;
        readonly int port;

        internal PrinterLink(string host, string serial, string code, Action<string> status,
            Action<Dictionary<string,object>> report, X509Certificate2Collection roots=null, int port=8883,
            Action<string> onPaired=null)
        {
            this.host=host; this.pairedSerial=serial ?? ""; this.code=code; this.status=status; this.report=report; this.port=port;
            this.onPaired=onPaired;
            anchors=roots ?? ReadRoots();
        }
        internal static X509Certificate2Collection ReadRoots()
        {
            var result=new X509Certificate2Collection();
            using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("printer-ca.pem"))
            using(var reader=new StreamReader(source))
                foreach(Match m in Regex.Matches(reader.ReadToEnd(),@"-----BEGIN CERTIFICATE-----(.*?)-----END CERTIFICATE-----",RegexOptions.Singleline))
                    result.Add(new X509Certificate2(Convert.FromBase64String(m.Groups[1].Value)));
            return result;
        }
        string VerifiedSerial(X509Certificate certificate, X509Chain supplied)
        {
            if(certificate==null) return null;
            using(var leaf=new X509Certificate2(certificate))
            using(var chain=new X509Chain())
            {
                chain.ChainPolicy.RevocationMode=X509RevocationMode.NoCheck;
                chain.ChainPolicy.ApplicationPolicy.Add(new System.Security.Cryptography.Oid("1.3.6.1.5.5.7.3.1"));
                chain.ChainPolicy.VerificationFlags=X509VerificationFlags.AllowUnknownCertificateAuthority;
                chain.ChainPolicy.ExtraStore.AddRange(anchors);
                if(supplied!=null) foreach(var part in supplied.ChainElements) chain.ChainPolicy.ExtraStore.Add(part.Certificate);
                if(!chain.Build(leaf) || chain.ChainElements.Count<2) return null;
                var root=chain.ChainElements[chain.ChainElements.Count-1].Certificate;
                if(!anchors.Contains(root)) return null;
                foreach(var type in new[]{X509NameType.SimpleName,X509NameType.DnsName})
                {
                    string name=leaf.GetNameInfo(type,false);
                    if(Regex.IsMatch(name,@"\A(?=[A-Za-z0-9]*[0-9])[A-Za-z0-9]{6,40}\z") &&
                        (pairedSerial=="" || string.Equals(name,pairedSerial,StringComparison.OrdinalIgnoreCase))) return name;
                }
                return null;
            }
        }
        static void Field(Stream buffer,string value)
        {
            byte[] bytes=Encoding.UTF8.GetBytes(value);
            buffer.WriteByte((byte)(bytes.Length>>8)); buffer.WriteByte((byte)bytes.Length);
            buffer.Write(bytes,0,bytes.Length);
        }
        static byte[] Frame(byte header,Action<MemoryStream> fields)
        {
            using(var body=new MemoryStream())
            using(var packet=new MemoryStream())
            {
                if(fields!=null) fields(body);
                packet.WriteByte(header);
                int left=(int)body.Length;
                do {int part=left%128; left/=128; packet.WriteByte((byte)(part|(left>0 ? 128 : 0)));} while(left>0);
                body.WriteTo(packet);
                return packet.ToArray();
            }
        }
        static async Task Write(Stream stream,byte[] packet)
        {
            await stream.WriteAsync(packet,0,packet.Length).ConfigureAwait(false);
        }
        static async Task ReadExactly(Stream s,byte[] data,int count)
        {
            int offset=0;
            while(offset<count)
            {
                int n=await s.ReadAsync(data,offset,count-offset).ConfigureAwait(false);
                if(n==0) throw new EndOfStreamException();
                offset+=n;
            }
        }
        internal sealed class Packet { internal byte Header; internal byte[] Body; }
        internal static async Task<Packet> ReadPacket(Stream s)
        {
            byte[] b=new byte[1]; await ReadExactly(s,b,1).ConfigureAwait(false);
            byte header=b[0]; int length=0;
            for(int shift=0;shift<28;shift+=7)
            {
                await ReadExactly(s,b,1).ConfigureAwait(false);
                length|=(b[0]&127)<<shift;
                if(length>2097152) throw new InvalidDataException();
                if((b[0]&128)==0)
                {
                    byte[] body=new byte[length]; await ReadExactly(s,body,length).ConfigureAwait(false);
                    return new Packet{Header=header,Body=body};
                }
            }
            throw new InvalidDataException();
        }
        byte[] SnapshotRequest(string serial)
        {
            return Frame(0x30,delegate(MemoryStream b){
                Field(b,"device/"+serial+"/request");
                byte[] query=Encoding.UTF8.GetBytes("{\"pushing\":{\"sequence_id\":\"0\",\"command\":\"pushall\"}}");
                b.Write(query,0,query.Length);
            });
        }
        internal async Task Listen(CancellationToken stop)
        {
            using(var tcp=new TcpClient())
            using(stop.Register(tcp.Close))
            using(var timeout=new System.Threading.Timer(delegate {tcp.Close();},null,12000,Timeout.Infinite))
            {
                await tcp.ConnectAsync(host,port).ConfigureAwait(false);
                string serial=null;
                using(var tls=new SslStream(tcp.GetStream(),false,(sender,cert,chain,errors)=>{
                    serial=VerifiedSerial(cert,chain);
                    return serial!=null;
                }))
                {
                    await tls.AuthenticateAsClientAsync(pairedSerial==""?host:pairedSerial,null,SslProtocols.Tls12,false).ConfigureAwait(false);
                    if(string.IsNullOrEmpty(serial))throw new AuthenticationException();
                    await Write(tls,Frame(0x10,delegate(MemoryStream b){
                        Field(b,"MQTT"); b.WriteByte(4); b.WriteByte(0xC2); b.WriteByte(0); b.WriteByte(40);
                        Field(b,"layer-"+Guid.NewGuid().ToString("N").Substring(0,16)); Field(b,"bblp"); Field(b,code);
                    })).ConfigureAwait(false);
                    Packet ack=await ReadPacket(tls).ConfigureAwait(false);
                    if(ack.Header!=0x20 || ack.Body.Length!=2) throw new InvalidDataException();
                    if(ack.Body[1]!=0) throw new LinkError("機器拒絕連線，請核對存取碼及區網設定");
                    pairedSerial=serial;
                    if(!announcedPair)
                    {
                        announcedPair=true;
                        if(onPaired!=null)onPaired(serial);
                    }
                    string topic="device/"+serial+"/report";
                    await Write(tls,Frame(0x82,delegate(MemoryStream b){b.WriteByte(0);b.WriteByte(1);Field(b,topic);b.WriteByte(0);})).ConfigureAwait(false);
                    ack=await ReadPacket(tls).ConfigureAwait(false);
                    if(ack.Header!=0x90 || ack.Body.Length!=3 || ack.Body[0]!=0 || ack.Body[1]!=1 || ack.Body[2]!=0)
                        throw new LinkError("無法讀取列印狀態，請檢查印表機的區網存取設定");
                    status("等待機器資料");
                    await Write(tls,SnapshotRequest(serial)).ConfigureAwait(false);
                    timeout.Change(80000,Timeout.Infinite);
                    Task<Packet> pending=ReadPacket(tls);
                    DateTime lastPing=DateTime.UtcNow, lastSnapshot=lastPing;
                    bool hasState=false;
                    while(!stop.IsCancellationRequested)
                    {
                        var now=DateTime.UtcNow;
                        int tillPing=Math.Max(1,20000-(int)(now-lastPing).TotalMilliseconds);
                        using(var tick=CancellationTokenSource.CreateLinkedTokenSource(stop))
                        {
                            Task delay=Task.Delay(tillPing,tick.Token);
                            var ready=await Task.WhenAny(pending,delay).ConfigureAwait(false);
                            tick.Cancel();
                            stop.ThrowIfCancellationRequested();
                            if(ready==pending)
                            {
                                ack=await pending.ConfigureAwait(false);
                                if((ack.Header>>4)==3 && ack.Body.Length>=2)
                                {
                                    int n=ack.Body[0]*256+ack.Body[1];
                                    if(n+2>ack.Body.Length || (ack.Header&6)!=0) throw new InvalidDataException();
                                    if(Encoding.UTF8.GetString(ack.Body,2,n)==topic)
                                    {
                                        var p=Telemetry.Parse(Encoding.UTF8.GetString(ack.Body,2+n,ack.Body.Length-2-n));
                                        if(p!=null && (p.ContainsKey("gcode_state") || p.ContainsKey("layer_num") || p.ContainsKey("mc_percent") || p.ContainsKey("device") || p.ContainsKey("stg_cur") || p.ContainsKey("stage") || p.ContainsKey("bed_temper")))
                                        {
                                            timeout.Change(80000,Timeout.Infinite);
                                            hasState |= p.ContainsKey("gcode_state");
                                        }
                                        if(p!=null) report(p);
                                    }
                                }
                                pending=ReadPacket(tls);
                            }
                        }
                        now=DateTime.UtcNow;
                        if((now-lastPing).TotalSeconds>=19.9)
                        {
                            await Write(tls,Frame(0xC0,null)).ConfigureAwait(false);
                            lastPing=now;
                            if(!hasState && (now-lastSnapshot).TotalSeconds>=19)
                            {
                                await Write(tls,SnapshotRequest(serial)).ConfigureAwait(false);
                                lastSnapshot=now;
                            }
                        }
                    }
                }
            }
        }
        internal async Task Run(CancellationToken token)
        {
            while(!token.IsCancellationRequested)
            {
                string error;
                try {status("連線中"); await Listen(token).ConfigureAwait(false); return;}
                catch(AuthenticationException){error=pairedSerial==""?DiscoveryFailure:"無法驗證這台印表機，請核對 IP，換機時請選「重新配對」";}
                catch(LinkError ex){error=ex.Message;}
                catch(Exception){error="收不到狀態，請檢查電源、IP 及區網連線";}
                if(token.IsCancellationRequested) return;
                status(error);
                try {await Task.Delay(6000,token).ConfigureAwait(false);} catch(OperationCanceledException){return;}
            }
        }
        sealed class LinkError:Exception {internal LinkError(string text):base(text){}}
    }
}
