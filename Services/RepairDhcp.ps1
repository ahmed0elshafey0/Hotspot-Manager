$ErrorActionPreference = 'Stop'

function Assert-NoShare {
    $manager = New-Object -ComObject HNetCfg.HNetShare
    $seen = 0
    foreach ($connection in $manager.EnumEveryConnection) {
        $enabled = $manager.INetSharingConfigurationForINetConnection($connection).SharingEnabled
        if ($null -eq $enabled) { throw 'Windows could not verify ICS. Nothing was changed.' }
        if ($enabled) { throw 'Stop the active Windows ICS share before repairing DHCP.' }
        $seen++
    }
    if (!$seen) { throw 'Windows reported no ICS adapters. Refresh and retry.' }
}

function Stop-SharingService {
    # SCM refuses to stop a service with active dependents, including ones that
    # started after preflight. ServiceController.Stop() may stop them recursively.
    & ([IO.Path]::Combine([Environment]::SystemDirectory,'sc.exe')) stop SharedAccess | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Windows rejected the SharedAccess stop request ($LASTEXITCODE)." }
}

function Start-SharingService($service) {
    $service.Refresh()
    if ($service.Status -eq 'StopPending') {
        $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(10))
    }
    if ($service.Status -eq 'Stopped') { $service.Start() }
    $service.WaitForStatus('Running', [TimeSpan]::FromSeconds(10))
    $service.Refresh()
    if ($service.Status -ne 'Running') { throw 'SharedAccess did not remain running.' }
}

function Invoke-DhcpRepair {
    Assert-NoShare
    $service = Get-Service -Name SharedAccess
    try {
        if ($service.StartType -eq 'Disabled') { throw 'SharedAccess is disabled. Check Windows Services.' }
        if ($service.Status -notin @('Running','Stopped')) { throw 'Windows sharing is busy. Retry shortly.' }
        if ($service.Status -eq 'Stopped') { Start-SharingService $service; return }
        if ($service.DependentServices | Where-Object { $_.Status -ne 'Stopped' }) {
            throw 'Another service depends on Windows sharing. Nothing was changed.'
        }
        Assert-NoShare
        $service.Refresh()
        if ($service.Status -ne 'Running') { throw 'Windows sharing changed. Retry shortly.' }
        Stop-SharingService
        try {
            $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(10))
            Start-SharingService $service
        } catch {
            $reason = $_.Exception.Message
            try { Start-SharingService $service }
            catch { throw "SharedAccess recovery failed. Check Windows Services. $reason / $($_.Exception.Message)" }
            throw "SharedAccess is running again, but DHCP repair was not confirmed. $reason"
        }
    } finally { $service.Dispose() }
}

Invoke-DhcpRepair
