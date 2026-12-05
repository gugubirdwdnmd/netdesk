$ProgressPreference="SilentlyContinue"
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$ErrorActionPreference='Stop'
$value=$env:NETDESK_VALUE
$action=[int]$env:NETDESK_ACTION
function Get-Target {
    if($value -notmatch '://'){ $value="https://$value" }
    $uri=[uri]$value
    if($uri.Scheme -notin 'http','https' -or !$uri.Host){throw '请输入 HTTP 或 HTTPS 地址'}
    $uri
}
function Get-LegacyConfiguration {
    Get-NetIPConfiguration | Format-List InterfaceAlias,IPv4Address,IPv6Address,IPv4DefaultGateway | Out-String
    Get-DnsClientServerAddress | Format-Table -AutoSize | Out-String -Width 200
    Get-NetRoute -PolicyStore ActiveStore | Sort-Object AddressFamily,DestinationPrefix,InterfaceIndex,NextHop | Select-Object DestinationPrefix,NextHop,InterfaceIndex,RouteMetric | Format-Table -AutoSize | Out-String -Width 200
    Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings' | Select-Object ProxyEnable,ProxyServer,AutoConfigURL | Out-String
    Get-Content "$env:SystemRoot\System32\drivers\etc\hosts"
}
function Get-LocalProxyState($settings){
    if(!$settings.ProxyEnable -or !$settings.ProxyServer){return}
    $listeners=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()
    foreach($item in $settings.ProxyServer.Split(';')){
        $endpoint=($item.Trim() -split '=',2)[-1]
        if(!$endpoint){continue}
        if($endpoint -notmatch '://'){$endpoint="http://$endpoint"}
        $target=$null
        if(![Uri]::TryCreate($endpoint,[UriKind]::Absolute,[ref]$target) -or !$target.IsLoopback -or $target.Port -lt 1){continue}
        $ip=$null
        $literal=[Net.IPAddress]::TryParse($target.DnsSafeHost,[ref]$ip)
        $local=@($listeners | Where-Object {
            if($_.Port -ne $target.Port){return $false}
            $address=$_.Address
            if(!$literal){return [Net.IPAddress]::IsLoopback($address) -or $address.Equals([Net.IPAddress]::Any) -or $address.Equals([Net.IPAddress]::IPv6Any)}
            return $address.Equals($ip) -or ($address.Equals([Net.IPAddress]::Any) -and $ip.AddressFamily -eq 'InterNetwork') -or ($address.Equals([Net.IPAddress]::IPv6Any) -and $ip.AddressFamily -eq 'InterNetworkV6')
        })
        if($local.Count){$state='发现监听'}
        elseif($literal -and $ip.AddressFamily -eq 'InterNetwork' -and @($listeners | Where-Object {$_.Port -eq $target.Port -and $_.Address.Equals([Net.IPAddress]::IPv6Any)}).Count){
            $state='仅发现 IPv6 通配监听，IPv4 可用性需连接验证'
        }else{$state='未发现监听'}
        "本机代理端口  $($target.Authority)  $state"
    }
}
function Get-Configuration {
    '# NetDesk network configuration v2'
    foreach($nic in Get-NetIPConfiguration | Sort-Object InterfaceIndex){
        foreach($addr in @($nic.IPv4Address)+@($nic.IPv6Address)){
            if($addr.IPAddress){"网卡 $($nic.InterfaceAlias)  地址 $($addr.IPAddress)/$($addr.PrefixLength)"}
        }
        foreach($gw in @($nic.IPv4DefaultGateway)+@($nic.IPv6DefaultGateway)){
            if($gw.NextHop){"网卡 $($nic.InterfaceAlias)  网关 $($gw.NextHop)"}
        }
    }
    foreach($dns in Get-DnsClientServerAddress | Sort-Object InterfaceIndex,AddressFamily){
        if($dns.ServerAddresses.Count){"DNS $($dns.InterfaceAlias)  $($dns.ServerAddresses -join ', ')"}
    }
    foreach($route in Get-NetRoute -PolicyStore ActiveStore | Sort-Object DestinationPrefix,InterfaceIndex,NextHop){
        "路由 $($route.DestinationPrefix)  接口 $($route.InterfaceAlias)  下一跳 $($route.NextHop)  度量 $($route.RouteMetric)"
    }
    $proxy=Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings'
    "代理启用  $([bool]$proxy.ProxyEnable)"
    "代理服务器  $($proxy.ProxyServer)"
    "自动代理脚本  $($proxy.AutoConfigURL)"
    Get-LocalProxyState $proxy
    foreach($entry in Get-Content "$env:SystemRoot\System32\drivers\etc\hosts"){
        $mapping=($entry -split '#',2)[0].Trim()
        if($mapping){"hosts  $($mapping -replace '\s+',' ')"}
    }
}
function Inspect-Http($uri,$follow){
    $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    for($hop=0;$hop -lt 8;$hop++){
        if(!$seen.Add($uri.GetLeftPart([UriPartial]::Query))){"跳转循环  $uri";break}
        foreach($method in 'HEAD','GET'){
            $request=[Net.HttpWebRequest]::Create($uri)
            $request.Method=$method
            $request.AllowAutoRedirect=$false
            $request.Timeout=4500
            if($method -eq 'GET'){$request.AddRange(0,0)}
            try{$response=$request.GetResponse()}catch [Net.WebException]{
                $response=$_.Exception.Response
                if(!$response){throw}
            }
            if($method -eq 'HEAD' -and [int]$response.StatusCode -in 405,501){
                $response.Close()
                "服务器不支持 HEAD，改用 GET 请求响应头"
                continue
            }
            break
        }
        try{
            "HTTP $([int]$response.StatusCode)  $uri"
            if($uri.Scheme -eq 'https' -and $request.ServicePoint.Certificate){
                $leaf=[Security.Cryptography.X509Certificates.X509Certificate2]::new($request.ServicePoint.Certificate)
                $chain=[Security.Cryptography.X509Certificates.X509Chain]::new()
                try{
                    "证书主体  $($leaf.Subject)"
                    "到期  $($leaf.NotAfter.ToString('yyyy-MM-dd HH:mm:ss'))"
                    $names=$leaf.Extensions | Where-Object {$_.Oid.Value -eq '2.5.29.17'}
                    if($names){"备用名称  $($names.Format($false))"}
                    $chain.ChainPolicy.RevocationMode='NoCheck'
                    $chain.ChainPolicy.UrlRetrievalTimeout=[TimeSpan]::FromSeconds(2)
                    $valid=$chain.Build($leaf)
                    "本机证书链验证（未检查吊销状态）  $valid"
                    foreach($node in $chain.ChainElements){"链节点  $($node.Certificate.Subject)"}
                }finally{$chain.Dispose();$leaf.Dispose()}
            }
            $next=$response.Headers['Location']
            if(!$next){if($follow){"最终地址  $uri"};break}
            "Location  $next"
            if(!$follow){break}
            if([int]$response.StatusCode -notin 301,302,303,307,308){"最终地址  $uri";break}
            $uri=[uri]::new($uri,$next)
            if($uri.Scheme -notin 'http','https'){"已停止：跳转目标协议为 $($uri.Scheme)";break}
            if($hop -eq 7){"已检查 8 个地址，下一跳尚未请求  $uri"}
        }finally{$response.Close()}
    }
}
try{
switch($action){
    27{
        $settings=Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings'
        "手动代理启用  $([bool]$settings.ProxyEnable)"
        "代理地址  $($settings.ProxyServer)"
        "自动配置脚本  $($settings.AutoConfigURL)"
        $states=@(Get-LocalProxyState $settings)
        $states
        if($states -match '未发现监听'){'启用的回环代理缺少监听。请核对代理客户端是否运行，或在 Windows 代理设置中核对该地址。'}
        elseif(!$settings.ProxyEnable -and $settings.ProxyServer){'保留了手动代理地址，当前手动代理开关已关闭。'}
    }
    25{
        $matches=@(Get-DnsClientCache | Where-Object {$_.Data -eq $value} | Select-Object -ExpandProperty Entry -Unique)
        if($matches.Count){$matches}else{'缓存内没有匹配名称'}
    }
    20{
        $ip=[Net.IPAddress]::Parse($value.Trim())
        $selection=Find-NetRoute -RemoteIPAddress $ip.IPAddressToString
        $route=$selection | Where-Object {$_.CimClass.CimClassName -eq 'MSFT_NetRoute'} | Select-Object -First 1
        $source=$selection | Where-Object {$_.CimClass.CimClassName -eq 'MSFT_NetIPAddress'} | Select-Object -First 1
        if(!$route){throw '系统未返回可用路由'}
        "目标  $ip";"出口网卡  $($route.InterfaceAlias)";"源地址  $($source.IPAddress)"
        "匹配前缀  $($route.DestinationPrefix)";"下一跳  $($route.NextHop)";"路由度量  $($route.RouteMetric)"
        "Windows 优先选择匹配位数最多的前缀；前缀长度相同时再比较路由与接口的综合度量。"
    }
    {$_ -in 0,1}{
        $rows=if($action -eq 1){Get-NetTCPConnection -State Listen}else{Get-NetTCPConnection}
        $rows | Select-Object @{n='Program';e={(Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue).ProcessName}},OwningProcess,LocalAddress,LocalPort,RemoteAddress,RemotePort,State | Sort-Object Program | Format-Table -AutoSize | Out-String -Width 240
    }
    {$_ -in 2,15}{
        $uri=Get-Target
        Get-LocalProxyState (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings')
        if($action -eq 15){Get-NetConnectionProfile -ErrorAction SilentlyContinue | Select-Object Name,InterfaceAlias | Format-Table | Out-String}
        $dnsTimer=[Diagnostics.Stopwatch]::StartNew()
        $ips=[Net.Dns]::GetHostAddresses($uri.IdnHost)
        "DNS  $($ips -join ', ')"
        "系统解析耗时  $($dnsTimer.ElapsedMilliseconds) ms"
        foreach($ip in $ips | Select-Object -First 6){
            $client=[Net.Sockets.TcpClient]::new($ip.AddressFamily)
            try{$sw=[Diagnostics.Stopwatch]::StartNew()
                if($client.ConnectAsync($ip,$uri.Port).Wait(2000)){"TCP  $ip  $($sw.ElapsedMilliseconds) ms"}else{"TCP  $ip  超时"}
            }catch{
                $reason=$_.Exception.GetBaseException()
                if($reason -is [Net.Sockets.SocketException]){
                    $meaning=switch($reason.SocketErrorCode.ToString()){
                        'AccessDenied'{'本机系统拒绝套接字访问'}
                        'ConnectionRefused'{'连接被拒绝'}
                        'NetworkUnreachable'{'网络不可达'}
                        'HostUnreachable'{'主机不可达'}
                        'TimedOut'{'超时'}
                        default{$reason.Message}
                    }
                    "TCP  $ip  $meaning（Windows $($reason.NativeErrorCode)）"
                }else{"TCP  $ip  $($reason.Message)"}
            }finally{$client.Dispose()}
        }
        foreach($family in 4,6){
            $af=if($family -eq 4){'InterNetwork'}else{'InterNetworkV6'}
            $target=$ips | Where-Object {$_.AddressFamily -eq $af} | Select-Object -First 1
            if(!$target){"IPv$family  无对应地址";continue}
            try{
                $route=Find-NetRoute -RemoteIPAddress $target.IPAddressToString -ErrorAction Stop |
                    Where-Object {$_.CimClass.CimClassName -eq 'MSFT_NetRoute'} | Select-Object -First 1
                "路由 IPv$family  $target  $($route.InterfaceAlias)  下一跳 $($route.NextHop)"
            }catch{"路由 IPv$family  无可用结果"}
            $curl=Join-Path $env:SystemRoot 'System32\curl.exe'
            if(!(Test-Path -LiteralPath $curl)){"IPv$family  系统未安装 curl，跳过分协议直连测试";continue}
            $format='HTTP=%{http_code}  IP=%{remote_ip}'
            if($uri.Scheme -eq 'https'){$format+='  TLS完成累计=%{time_appconnect}s'}
            $format+='  首字节累计=%{time_starttransfer}s'
            $response=& $curl -q "-$family" --noproxy '*' --globoff --head --silent --output NUL --connect-timeout 2 --max-time 4 --write-out $format -- $uri.AbsoluteUri
            $code=$LASTEXITCODE
            if($code -ne 0 -and $response -match '^HTTP=000'){$response='HTTP=000  未收到 HTTP 状态码'}
            $state=switch($code){0{'完成'} 6{'解析失败'} 7{'连接失败'} 28{'超时'} 35{'TLS 握手失败'} 60{'证书验证失败'} default{"curl 错误 $code"}}
            "IPv$family  直连  $state  $response"
        }
        "系统请求路径（使用系统代理设置）"
        Inspect-Http $uri $false
    }
    3{Get-WinEvent -LogName 'Microsoft-Windows-WLAN-AutoConfig/Operational' -MaxEvents 40 | Format-List TimeCreated,Id,Message | Out-String}
    {$_ -in 4,5}{
        $path=Join-Path $env:LOCALAPPDATA 'NetDesk\baseline.txt'
        if($action -eq 4){
            $lines=@(Get-Configuration)
            [IO.Directory]::CreateDirectory((Split-Path $path))|Out-Null
            $temp="$path.$([guid]::NewGuid()).tmp"
            try{
                [IO.File]::WriteAllLines($temp,[string[]]$lines)
                if([IO.File]::Exists($path)){[IO.File]::Replace($temp,$path,[NullString]::Value)}else{[IO.File]::Move($temp,$path)}
            }finally{if([IO.File]::Exists($temp)){[IO.File]::Delete($temp)}}
            "已保存 $path";$lines
        }elseif(Test-Path -LiteralPath $path){
            $before=[IO.File]::ReadAllLines($path)
            $after=if($before.Count -gt 0 -and $before[0] -eq '# NetDesk network configuration v2'){Get-Configuration}
                else{((Get-LegacyConfiguration) -join "`n") -split '\r?\n'}
            $changes=Compare-Object $before @($after) -CaseSensitive
            if(!$changes){'配置一致'}
            foreach($row in $changes){
                if($row.SideIndicator -eq '<='){"基线中  $($row.InputObject)"}else{"当前有  $($row.InputObject)"}
            }
        }else{'请先保存配置基线'}
    }
    6{Get-Target | Format-List Scheme,Host,IdnHost,Port,AbsolutePath,Query,Fragment | Out-String}
    7{Inspect-Http (Get-Target) $true}
    8{$sig=Get-AuthenticodeSignature -LiteralPath $value;"签名状态  $($sig.Status)";if($sig.SignerCertificate){"发布者  $($sig.SignerCertificate.Subject)"};$sig.StatusMessage}
    9{
        $rr,$queryName,$server=$value -split "`n",3
        if($rr -notin 'A','AAAA','CNAME','MX','TXT','NS','SOA','SRV','PTR' -or !$queryName){throw '查询参数无效'}
        $options=@{Name=$queryName;Type=$rr;DnsOnly=$true;NoHostsFile=$true;QuickTimeout=$true}
        if($server){$options.Server=[Net.IPAddress]::Parse($server).IPAddressToString}
        $sw=[Diagnostics.Stopwatch]::StartNew()
        try{
            $records=@(Resolve-DnsName @options)
            "耗时  $($sw.ElapsedMilliseconds) ms"
            if(!$records.Count){'未返回记录'}
            $records | Format-List | Out-String -Width 180
        }catch{"耗时  $($sw.ElapsedMilliseconds) ms";"查询失败  $($_.Exception.Message)"}
    }
    10{
        $addr,$prefix=$value.Split('/')
        $ip=[Net.IPAddress]::Parse($addr)
        if($ip.AddressFamily -ne 'InterNetwork' -or $prefix -notmatch '^\d{1,2}$' -or [int]$prefix -gt 32){throw '请输入 IPv4/CIDR'}
        $bytes=$ip.GetAddressBytes()
        $network=@();$last=@();$mask=@()
        foreach($i in 0..3){
            $bits=[Math]::Max(0,[Math]::Min(8,[int]$prefix-8*$i))
            $m=256-[int][Math]::Pow(2,8-$bits)
            $mask+=$m;$network+=($bytes[$i] -band $m);$last+=($bytes[$i] -bor (255-$m))
        }
        "掩码  $($mask -join '.')";"网络地址  $($network -join '.')";"最后地址  $($last -join '.')";"地址数  $([Math]::Pow(2,32-[int]$prefix))"
    }
    11{[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($value))}
    12{[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($value))}
    14{$profile=Get-NetFirewallProfile | Where-Object Enabled | Select-Object -First 1;$path=[Environment]::ExpandEnvironmentVariables($profile.LogFileName);Get-Content -LiteralPath $path -Tail 120}
}
}catch{"检查失败  $($_.Exception.GetBaseException().Message)"}
