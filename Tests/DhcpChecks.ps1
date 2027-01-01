# Load only functions. Never evaluate the entry point, COM accessor or SCM command.
$ErrorActionPreference = 'Stop'
$source = Get-Content -Raw (Join-Path $PSScriptRoot '../Services/RepairDhcp.ps1')
$ast = [scriptblock]::Create($source).Ast
foreach ($fn in $ast.EndBlock.Statements) {
    if ($fn -is [Management.Automation.Language.FunctionDefinitionAst] -and
        $fn.Name -in @('Start-SharingService','Invoke-DhcpRepair','Assert-NoShare')) {
        . ([scriptblock]::Create($fn.Extent.Text))
    }
}
function Get-Service($Name) { if ($Name -ne 'SharedAccess') { throw 'Wrong service' }; $fixture }
function Stop-SharingService {
    $fixture.Stops++
    if ($case -eq 'refused') { throw 'refused' }
    $fixture.Status = 'StopPending'
}
function New-Object($ComObject) {
    if ($ComObject -ne 'HNetCfg.HNetShare') { throw 'Unexpected COM object' }
    $fixture.Checks++
    $share=[pscustomobject]@{EnumEveryConnection=@(1,2)}
    if ($case -eq 'empty') { $share.EnumEveryConnection=@() }
    $share | Add-Member ScriptMethod INetSharingConfigurationForINetConnection {
        param($id)
        if ($case -eq 'unknown') { return @{} }
        return @{SharingEnabled=($id -eq 2 -and ($case -eq 'active' -or ($case -eq 'race' -and $fixture.Checks -eq 2)))}
    }
    return $share
}
foreach ($case in 'empty','unknown','active','race','disabled','pending','dependent','refused','stopped','running','retry','timeout','failed') {
    $fixture = [pscustomobject]@{Status='Running';StartType='Manual';DependentServices=@();Checks=0;Stops=0;Starts=0;Disposed=$false}
    $fixture | Add-Member ScriptMethod Refresh {}
    $fixture | Add-Member ScriptMethod Dispose { $this.Disposed=$true }
    $fixture | Add-Member ScriptMethod WaitForStatus {
        param($want,$deadline)
        if ($case -eq 'timeout' -and $this.Status -eq 'StopPending') { $this.Status='Stopped'; throw 'timeout' }
        if ($this.Status -eq 'StopPending') { $this.Status='Stopped' }
        if ($this.Status -ne $want) { throw 'unexpected status' }
    }
    $fixture | Add-Member ScriptMethod Start {
        $this.Starts++
        if ($case -eq 'failed' -or ($case -eq 'retry' -and $this.Starts -eq 1)) { throw 'start failed' }
        $this.Status='Running'
    }
    switch ($case) {
        disabled { $fixture.StartType='Disabled' }
        stopped { $fixture.Status='Stopped' }
        pending { $fixture.Status='StartPending' }
        dependent { $fixture.DependentServices=@(@{Status='Running'}) }
    }
    $message=''
    try { Invoke-DhcpRepair } catch { $message=$_.Exception.Message }
    $starts = if ($case -in 'retry','failed') { 2 } elseif ($case -in 'running','stopped','timeout') { 1 } else { 0 }
    $stops = [int]($case -in 'refused','running','retry','timeout','failed')
    if ($fixture.Starts -ne $starts -or $fixture.Stops -ne $stops -or
        ($case -notin 'empty','unknown','active' -and !$fixture.Disposed) -or
        (($message -eq '') -ne ($case -in 'running','stopped')) -or
        ($case -in 'retry','timeout' -and ($message -notmatch 'running again' -or $fixture.Status -ne 'Running')) -or
        ($case -eq 'failed' -and $message -notmatch 'recovery failed')) { throw "Failed $case $message $fixture" }
    Write-Output "Passed $case"
}
