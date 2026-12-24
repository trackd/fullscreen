# Copyright: (c) 2026, Jordan Borean (@jborean93) <jborean93@gmail.com>
# MIT License (see RemoteSessionCallback.LICENSE)
# Adapted from https://gist.github.com/jborean93/f5605dc05d9395831800753014222b7b

using namespace System.Collections.Generic
using namespace System.Management.Automation
using namespace System.Management.Automation.Host
using namespace System.Management.Automation.Language
using namespace System.Management.Automation.Runspaces

# Inspired by https://gist.github.com/SeeminglyScience/1b72f0fde3840b275dd23b4104776c5d

function New-PSSessionCallback {
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'Creates an in-memory definition only.')]
    [OutputType('PSSessionCallback')]
    param (
        [Parameter(Mandatory, Position = 0)]
        [ValidatePattern('^[\w-]+$')]
        [string]
        $Name,

        [Parameter(Mandatory, Position = 1)]
        [scriptblock]
        $Callback,

        [Parameter()]
        [scriptblock]
        $Pre,

        [Parameter()]
        [scriptblock]
        $Post = { $args },

        [Parameter()]
        [object]
        $State
    )

    [PSCustomObject]@{
        PSTypeName = 'PSSessionCallback'
        Name = $Name
        Pre = $Pre
        Callback = $Callback
        Post = $Post
        State = $State
    }
}

function Register-FullscreenSessionCallback {
    [CmdletBinding()]
    param (
        [Parameter(Mandatory)]
        [System.Management.Automation.Runspaces.PSSession]
        $ExistingSession,

        [Parameter(ValueFromPipeline)]
        [PSTypeName('PSSessionCallback')]
        [PSObject[]]
        $Callback
    )
    begin {
        if (-not ($Host -and $Host -is [IHostSupportsInteractiveSession])) {
            $e = [ErrorRecord]::new(
                [ArgumentException]"The host does not support the required user interface.",
                "HostIsNotInteractive",
                [ErrorCategory]::InvalidArgument,
                $null)
            $PSCmdlet.ThrowTerminatingError($e)
        }

        # A session-specific identifier prevents unrelated forwarded events from
        # invoking the local editor callback.
        $invokeEventName = 'Fullscreen.RemoteEdit.' + [guid]::NewGuid().ToString('N')
        $remoteEventName = $invokeEventName + '.Remote'
        $remoteModuleName = 'FullscreenRemoteEditor_' + [guid]::NewGuid().ToString('N')

        $OnInvoke = {
            param ($Name, $Id, $Arguments, $NamedArguments)

            # The remote function is blocked until we tell it we're done, so the
            # console isn't reading input and Callback can use it freely.
            $output = [List[object]]::new()
            $errors = [List[string]]::new()
            $errorMessage = $null
            try {
                # The callback is bound to the caller's session state so it can't
                # see $Sender, give it the details it may need as a variable.
                $entry = $sessionContext.Callbacks[$Name]
                $context = [PSCustomObject]@{
                    PSTypeName = 'PSSessionCallbackContext'
                    Name = $Name
                    State = $entry.State
                    ConnectionInfo = $sessionContext.ConnectionInfo
                }
                $namedArgs = if ($NamedArguments) { $NamedArguments } else { @{} }

                # The invoker runs in a new scope of the callback's session state with
                # the context defined, so the callback inherits it as a child scope.
                # The callback and its arguments are private, private variables aren't
                # visible to child scopes so they can't conflict with anything the
                # callback uses.
                $variables = [List[PSVariable]]::new()
                $variables.Add([PSVariable]::new('PSSessionCallbackContext', $context))
                $variables.Add([PSVariable]::new('Callback', $entry.Callback, 'Private'))
                $variables.Add([PSVariable]::new('NamedArguments', $namedArgs, 'Private'))
                $variables.Add([PSVariable]::new('PositionalArguments', @($Arguments), 'Private'))

                # Collect non-terminating errors so they can be written remotely,
                # otherwise they only go to this event action and are easily missed.
                # Their position isn't reliable when raised in an event action, so
                # only the message is sent.
                & { $entry.Invoker.InvokeWithContext($null, $variables) } 2>&1 | ForEach-Object {
                    if ($_ -is [ErrorRecord]) {
                        $errors.Add("$_")
                    }
                    else {
                        $output.Add($_)
                    }
                }
            }
            catch {
                # InvokeWithContext wraps errors from the callback, unwrap it so the
                # message and position are the callback's own. Include where it failed
                # as the remote side only sees this text.
                $err = $_
                if ($err.Exception -is [MethodInvocationException] -and
                    $err.Exception.InnerException -is [IContainsErrorRecord]) {
                    $err = $err.Exception.InnerException.ErrorRecord
                }
                $errorMessage = "$err`n$($err.InvocationInfo.PositionMessage)"
            }

            # The remote function still holds the remote runspace, we use a nested
            # pipeline which is run in the while loop statements to trigger the loop
            # to exit and the remote function to continue.
            $complete = $sessionContext.Runspace.CreateNestedPipeline(
                'param ($ModuleName, $Id, $Output, $Errors, $ErrorMessage) & (Get-Module -Name $ModuleName) { $script:Completed = @{ Id = $args[0]; Output = $args[1]; Errors = $args[2]; ErrorMessage = $args[3] } } $Id $Output $Errors $ErrorMessage',
                $false)
            try {
                $complete.Commands[0].Parameters.Add('ModuleName', $sessionContext.ModuleName)
                $complete.Commands[0].Parameters.Add('Id', $Id)
                $complete.Commands[0].Parameters.Add('Output', $output.ToArray())
                $complete.Commands[0].Parameters.Add('Errors', $errors.ToArray())
                $complete.Commands[0].Parameters.Add('ErrorMessage', $errorMessage)
                $null = $complete.Invoke()
            }
            finally {
                $complete.Dispose()
            }
        }

        # Subscribe to the event the remote functions raise to run their Callback
        # scriptblock here. Every session shares this subscriber, the forwarded
        # event's sender says which session it came from.
        # Evaluated in the callback's session state to get an invoker bound to it, see
        # the process block.
        $invokerFactory = [ScriptBlock]::Create(
            '{ & $Callback @NamedArguments @PositionalArguments }')

        $localCallbacks = @{}
        $definitions = [List[hashtable]]::new()
    }
    process {
        foreach ($c in $Callback) {
            # PSTypeName only checks the type name, so check the properties in case the
            # definition wasn't made by New-PSSessionCallback.
            $invalid = @(
                foreach ($prop in 'Callback', 'Pre', 'Post') {
                    # Pre is optional, Callback's declaration is used without it.
                    if ($prop -eq 'Pre' -and $null -eq $c.Pre) {
                        continue
                    }
                    if ($c.$prop -isnot [scriptblock]) {
                        $prop
                    }
                }
            )
            if ($invalid) {
                $e = [ErrorRecord]::new(
                    [ArgumentException]"The callback definition has invalid values for $($invalid -join ', '). Create it with New-PSSessionCallback.",
                    "InvalidCallback",
                    [ErrorCategory]::InvalidArgument,
                    $c)
                $PSCmdlet.WriteError($e)
                continue
            }

            if ($localCallbacks.ContainsKey($c.Name)) {
                $e = [ErrorRecord]::new(
                    [ArgumentException]"A callback named '$($c.Name)' was already provided, ignoring this one.",
                    "DuplicateCallbackName",
                    [ErrorCategory]::InvalidArgument,
                    $c)
                $PSCmdlet.WriteError($e)
                continue
            }
            # A scriptblock runs in the session state it was created in, so the
            # callback can't see variables from this script's scopes. Evaluating the
            # unbound factory in the callback's session state, its module or otherwise
            # the caller's, gives an invoker bound to the same session state. Only the
            # scriptblock literal is evaluated, nothing is defined there.
            $sessionState = if ($c.Callback.Module) {
                $c.Callback.Module.SessionState
            }
            else {
                $PSCmdlet.SessionState
            }
            $localCallbacks[$c.Name] = @{
                Callback = $c.Callback
                State = $c.State
                Invoker = $ExecutionContext.InvokeCommand.InvokeScript(
                    $sessionState,
                    $invokerFactory)[0]
            }

            # The remote function takes Pre's parameters, or Callback's without a Pre.
            # Taking the text up to the end of the param block also keeps its
            # attributes, like [CmdletBinding()], and any comment-based help before it.
            # This allows us to define the wrapper function on the remote side with the
            # same declaration for tab completion, help, etc.
            # .Ast isn't used as its offsets are into the original script, and include
            # the braces for a literal, not into the ToString() text.
            $declarationText = if ($c.Pre) { $c.Pre.ToString() } else { $c.Callback.ToString() }
            $declarationAst = [Parser]::ParseInput($declarationText, [ref]$null, [ref]$null)
            $paramText = if ($declarationAst.ParamBlock) {
                $declarationText.Substring(0, $declarationAst.ParamBlock.Extent.EndOffset)
            }

            # Assigned through a variable as an if expression without output stored
            # directly in the hashtable serializes as an empty object, not $null.
            $preText = $null
            if ($c.Pre) {
                $preText = $c.Pre.ToString()
            }

            $definitions.Add(@{
                Name = $c.Name
                ParamBlock = $paramText
                Pre = $preText
                Post = $c.Post.ToString()
                State = $c.State
            })
        }
    }
    end {
        $ErrorActionPreference = 'Stop'

        $setupScript = {
            param ($EventName, $Definitions, $ModuleName)

            foreach ($definition in $Definitions) {
                if ((Test-Path -LiteralPath "Alias:\$($definition.Name)") -or (Test-Path -LiteralPath "Function:\$($definition.Name)")) {
                    throw "The remote command '$($definition.Name)' already exists; it was not replaced."
                }
            }
            # Setup event forwarding so the callback functions can raise the event on
            # the client side.
            $null = $Host.Runspace.Events.SubscribeEvent(
                $null,       # source
                $EventName,  # eventName
                $EventName,  # sourceIdentifier
                $null,       # data
                $null,       # action
                $true,       # supportEvent
                $true)       # forwardEvent

            New-Module -Name $ModuleName -ScriptBlock {
                param ($EventName, $Definitions)

                $script:EventName = $EventName
                $script:Callbacks = @{}
                $script:Completed = $null

                function Invoke-PSSessionCallback {
                    param ($Name, $BoundParameters, $UnboundArguments)

                    # $args is an array when the function has one and null in an
                    # advanced function. Splatting null passes a null argument.
                    if ($null -eq $UnboundArguments) {
                        $UnboundArguments = @()
                    }

                    # Pre and Post are dot-sourced into the top scope of a new, empty
                    # module so Post can use variables Pre set. Being a separate session
                    # state, they can't see or clobber the variables here or in this
                    # module, and nothing carries over to the next call.
                    $callback = $script:Callbacks[$Name]
                    $scope = [PSModuleInfo]::new($true)
                    $scope.SessionState.PSVariable.Set(
                        'PSSessionCallbackContext',
                        [PSCustomObject]@{
                            PSTypeName = 'PSSessionCallbackContext'
                            Name = $Name
                            State = $callback.State
                        })
                    $localOutput = @(if ($callback.Pre) {
                        $localArgs = @(. $scope.NewBoundScriptBlock($callback.Pre) @BoundParameters @UnboundArguments)
                        Invoke-LocalCallback -Name $Name -Arguments $localArgs
                    }
                    else {
                        # Without a Pre the function has Callback's parameters, so pass
                        # them by name. Switches are sent as a bool as a deserialized
                        # SwitchParameter is always truthy.
                        $named = @{}
                        foreach ($kvp in $BoundParameters.GetEnumerator()) {
                            $value = $kvp.Value
                            if ($value -is [switch]) {
                                $value = $value.IsPresent
                            }
                            $named[$kvp.Key] = $value
                        }
                        Invoke-LocalCallback -Name $Name -Arguments $UnboundArguments -NamedArguments $named
                    })
                    . $scope.NewBoundScriptBlock($callback.Post) @localOutput
                }

                function Invoke-LocalCallback {
                    param ($Name, $Arguments, $NamedArguments)

                    # Raise the event which runs Callback on the client, then block
                    # until it's done so the repl does not prompt for further input
                    # while the client is still processing the callback.
                    $id = [Guid]::NewGuid().ToString()
                    $script:Completed = $null
                    $null = $Host.Runspace.Events.GenerateEvent(
                        $script:EventName,         # sourceIdentifier
                        $null,                     # sender
                        @($Name, $id, $Arguments, $NamedArguments), # args
                        $null)                     # extraData

                    # The client stores the result in $script:Completed through a nested
                    # pipeline. That only runs between statements here, so poll rather
                    # than block on a wait handle. While only one callback can be
                    # waiting at a time, the id check means we ignore a late result from
                    # a previous callback that was stopped with Ctrl+C.
                    while ($script:Completed.Id -ne $id) {
                        Start-Sleep -Milliseconds 200
                    }
                    $result = $script:Completed
                    $script:Completed = $null

                    foreach ($e in $result.Errors) {
                        Write-Error -Message "Callback for '$Name' error: $e" -ErrorId CallbackError
                    }
                    if ($result.ErrorMessage) {
                        throw "Callback for '$Name' failed: $($result.ErrorMessage)"
                    }
                    $result.Output
                }

                # Define each callback as a function taking Pre's parameters that hands
                # them to Invoke-PSSessionCallback.
                foreach ($d in $Definitions) {
                    $pre = $null
                    if ($d.Pre) {
                        $pre = [ScriptBlock]::Create($d.Pre)
                    }
                    $script:Callbacks[$d.Name] = @{
                        Pre = $pre
                        Post = [ScriptBlock]::Create($d.Post)
                        State = $d.State
                    }

                    # We bind the function to this module so that it runs inside the
                    # module's scope and not the global one where it would be called. It
                    # looks up its own name so the name is never written into the script
                    # text.
                    $function = $ExecutionContext.SessionState.Module.NewBoundScriptBlock(
                        [ScriptBlock]::Create(@"
$($d.ParamBlock)
Invoke-PSSessionCallback -Name `$MyInvocation.MyCommand.Name -BoundParameters `$PSBoundParameters -UnboundArguments `$args
"@))
                    Set-Item -LiteralPath "function:$($d.Name)" -Value $function
                }

                Export-ModuleMember -Function @($Definitions | ForEach-Object Name)
            } -ArgumentList $EventName, $Definitions | Import-Module -Global
        }

        $connInfo = $ExistingSession.Runspace.ConnectionInfo
        $ps = $null
        $runspace = $ExistingSession.Runspace
        try {
            $sessionContext = [PSCustomObject]@{
                Runspace = $runspace
                ConnectionInfo = $connInfo
                Callbacks = $localCallbacks
                ModuleName = $remoteModuleName
            }
            $localEvents = $Host.Runspace.Events
            $subscriber = $localEvents.SubscribeEvent(
                $null, $invokeEventName, $invokeEventName, $null, $OnInvoke.GetNewClosure(), $true, $false)
            $subscriber.Action.Module.SessionState.PSVariable.Set('sessionContext', $sessionContext)
            $discardSubscriber = $localEvents.SubscribeEvent(
                $null, $remoteEventName, $remoteEventName, $null, {}, $true, $false)
            # Events can arrive on a thread with no PowerShell runspace. The
            # managed bridge forwards them and detaches itself on session close.
            $bridgeType = $innerMod.ExportedCmdlets['Show-CodeEditor'].ImplementingType.Assembly.GetType('fullscreen.Editing.RemoteEventBridge', $true)
            $bridge = [Activator]::CreateInstance($bridgeType, @(
                $runspace, $localEvents, $subscriber, $discardSubscriber, $remoteEventName, $invokeEventName, $sessionContext
            ))

            $ps = [PowerShell]::Create()
            $ps.Runspace = $runspace
            # Run it in a child scope so its parameters don't become global variables in
            # the remote session.
            $null = $ps.AddScript($setupScript, $true).
                AddArgument($remoteEventName).
                AddArgument(@($definitions)).
                AddArgument($remoteModuleName)

            try {
                $null = $ps.Invoke()
            }
            catch {
                throw
            }

            # Check if any non-terminating errors occurred during the setup script.
            if ($ps.HadErrors) {
                foreach ($e in $ps.Streams.Error) {
                    $e.ErrorDetails = "An error occurred while setting up the remote session: $e"
                    $PSCmdlet.WriteError($e)
                }

                throw 'The remote editor callback could not be initialized.'
            }

        }
        catch {
            if ($bridge) {
                $bridge.Dispose()
            }
            else {
                if ($subscriber -and $localEvents.GetEventSubscribers($invokeEventName)) {
                    $localEvents.UnsubscribeEvent($subscriber)
                }
                if ($discardSubscriber -and $localEvents.GetEventSubscribers($remoteEventName)) {
                    $localEvents.UnsubscribeEvent($discardSubscriber)
                }
            }
            $PSCmdlet.ThrowTerminatingError($_)
        }
        finally {
            if ($ps) {
                $ps.Dispose()
            }
        }
    }
}
