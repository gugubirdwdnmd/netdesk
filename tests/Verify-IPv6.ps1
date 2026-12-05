# Run with Windows PowerShell on the Windows machine being tested.
$ErrorActionPreference = 'Stop'
$exe = Join-Path (Split-Path $PSScriptRoot) 'NetDesk.exe'
$assembly = [Reflection.Assembly]::LoadFrom($exe)
$check = $assembly.GetType('Desk').GetMethod('Check', [Reflection.BindingFlags]'Static,NonPublic')
$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::IPv6Loopback, 0)
$worker = $null
$pending = $null
try {
    $listener.Start()
    $url = "http://[::1]:$($listener.LocalEndpoint.Port)/"
    # Start the real binary's check in a second runspace while this one handles requests.
    $worker = [PowerShell]::Create()
    [void]$worker.AddScript({
        param($method, $target)
        $method.Invoke($null, @(2, $target))
    }).AddArgument($check).AddArgument($url)
    $pending = $worker.BeginInvoke()
    $deadline = [DateTime]::UtcNow.AddSeconds(55)
    $requests = 0
    while (!$pending.IsCompleted -and [DateTime]::UtcNow -lt $deadline) {
        if (!$listener.Pending()) { Start-Sleep -Milliseconds 25; continue }
        $client = $listener.AcceptTcpClient()
        try {
            $stream = $client.GetStream()
            $stream.ReadTimeout = 2000
            $reader = [IO.StreamReader]::new($stream)
            $line = $reader.ReadLine()
            if ($line -like 'HEAD *' -or $line -like 'GET *') {
                while ($reader.ReadLine()) {}
                $reply = [Text.Encoding]::ASCII.GetBytes("HTTP/1.1 204 No Content`r`nConnection: close`r`n`r`n")
                $stream.Write($reply, 0, $reply.Length)
                $requests++
            }
        } finally { $client.Dispose() }
    }
    if (!$pending.IsCompleted) { throw 'NetDesk IPv6 check timed out.' }
    $result = ($worker.EndInvoke($pending) | Out-String)
    $result
    if ($requests -lt 1 -or $result -notmatch '(?m)^IPv6\s+.*HTTP=204\s+IP=::1') {
        throw 'The IPv6 HTTP success path was not confirmed. See the diagnostic output above.'
    }
    'PASS: the delivered NetDesk binary received HTTP 204 over IPv6 loopback.'
} finally {
    $listener.Stop()
    if ($worker) { $worker.Dispose() }
}
