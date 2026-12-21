$ErrorActionPreference = 'Stop'
try {
    $stop = [System.Threading.EventWaitHandle]::OpenExisting('Local\JaxESP.Stop')
} catch [System.Threading.WaitHandleCannotBeOpenedException] {
    return
}
try {
    $stop.Set() | Out-Null
} finally {
    $stop.Dispose()
}
