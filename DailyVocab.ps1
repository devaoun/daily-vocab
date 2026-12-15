param(
    [int]$IntervalMinutes = 0,
    [switch]$ForceShow
)

Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName WindowsBase
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Speech
Add-Type -AssemblyName System.Web

# Ensure single instance
$mutexCreated = $false
$mutex = New-Object System.Threading.Mutex($true, "Global\DailyVocabPopupAppMutex", [ref]$mutexCreated)
if (-not $mutexCreated) {
    if ($ForceShow) {
        [System.Windows.Forms.MessageBox]::Show(
            "โปรแกรม Daily Vocab กำลังทำงานอยู่แล้วครับ (ดูที่ไอคอนมุมขวาล่าง / System Tray)",
            "Daily Vocab",
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Information
        ) | Out-Null
    }
    exit 0
}

$ScriptDir    = Split-Path -Parent $MyInvocation.MyCommand.Path
$VocabPath    = Join-Path $ScriptDir "vocab.json"
$StatePath    = Join-Path $ScriptDir "state.json"
$SettingsPath = Join-Path $ScriptDir "settings.json"
$StartupShortcutPath = Join-Path ([Environment]::GetFolderPath("Startup")) "DailyVocab.lnk"
$TargetVbs    = Join-Path $ScriptDir "Start-DailyVocab.vbs"
$Utf8NoBom    = New-Object System.Text.UTF8Encoding($false)

if (-not (Test-Path $VocabPath)) {
    [System.Windows.Forms.MessageBox]::Show("ไม่พบไฟล์ vocab.json ใน $ScriptDir", "Daily Vocab Error") | Out-Null
    exit 1
}

$VocabList = [System.IO.File]::ReadAllText($VocabPath, $Utf8NoBom) | ConvertFrom-Json
$VocabById = @{}
foreach ($vItem in $VocabList) {
    $VocabById[[int]$vItem.id] = $vItem
}
$Rng = New-Object System.Random
$Speech = New-Object System.Speech.Synthesis.SpeechSynthesizer

$script:ActiveWindow   = $null
$script:SettingsWindow = $null
$script:Timer          = $null
$script:CachedSettings = $null
$script:CachedState    = $null

function Get-Settings {
    if ($null -ne $script:CachedSettings) {
        return $script:CachedSettings
    }
    $defaults = [PSCustomObject]@{
        interval_minutes = 60
        words_per_day    = 1
        auto_speak       = $false
        speech_rate      = 0
        window_position  = "CenterScreen"
        font_scale       = "Large"
        topmost          = $true
    }

    if (Test-Path $SettingsPath) {
        try {
            $raw = [System.IO.File]::ReadAllText($SettingsPath, $Utf8NoBom)
            if (-not [string]::IsNullOrWhiteSpace($raw)) {
                $loaded = $raw | ConvertFrom-Json
                if ($null -ne $loaded.interval_minutes -and [int]$loaded.interval_minutes -ge 1) {
                    $defaults.interval_minutes = [int]$loaded.interval_minutes
                }
                if ($null -ne $loaded.words_per_day -and [int]$loaded.words_per_day -ge 1) {
                    $defaults.words_per_day = [int]$loaded.words_per_day
                }
                if ($null -ne $loaded.auto_speak)      { $defaults.auto_speak      = [bool]$loaded.auto_speak }
                if ($null -ne $loaded.speech_rate)     { $defaults.speech_rate     = [int]$loaded.speech_rate }
                if ($loaded.window_position -in @("CenterScreen", "BottomRight", "TopRight")) {
                    $defaults.window_position = $loaded.window_position
                }
                if ($loaded.font_scale -in @("Normal", "Large", "ExtraLarge")) {
                    $defaults.font_scale = $loaded.font_scale
                }
                if ($null -ne $loaded.topmost)         { $defaults.topmost         = [bool]$loaded.topmost }
            }
        } catch {}
    } else {
        Save-Settings $defaults
    }

    if ($IntervalMinutes -ge 1) {
        $defaults.interval_minutes = $IntervalMinutes
    }

    $script:CachedSettings = $defaults
    return $defaults
}

function Save-Settings {
    param($SettingsObj)
    $script:CachedSettings = $SettingsObj
    $json = $SettingsObj | ConvertTo-Json -Depth 5
    [System.IO.File]::WriteAllText($SettingsPath, $json, $Utf8NoBom)
}

function Set-StartupShortcut {
    param([bool]$Enabled)
    if ($Enabled) {
        $wsh = New-Object -ComObject WScript.Shell
        $sc  = $wsh.CreateShortcut($StartupShortcutPath)
        $sc.TargetPath       = "wscript.exe"
        $sc.Arguments        = "`"$TargetVbs`""
        $sc.WorkingDirectory = $ScriptDir
        $sc.Description      = "Daily Vocab - English Word Every Hour Until Read"
        $sc.Save()
    } else {
        if (Test-Path $StartupShortcutPath) {
            Remove-Item $StartupShortcutPath -Force -ErrorAction SilentlyContinue
        }
    }
}

function Resolve-ExampleThai {
    param($WordObj)
    if ($null -eq $WordObj -or [string]::IsNullOrWhiteSpace($WordObj.example)) { return }
    if (-not [string]::IsNullOrWhiteSpace($WordObj.example_th) -and -not $WordObj.example_th.StartsWith("ความหมายอังกฤษ:")) {
        return
    }
    try {
        $q = [System.Web.HttpUtility]::UrlEncode($WordObj.example)
        $res = Invoke-RestMethod -Uri "https://api.mymemory.translated.net/get?q=$q&langpair=en|th" -TimeoutSec 4
        if ($null -ne $res -and $null -ne $res.responseData -and -not [string]::IsNullOrWhiteSpace($res.responseData.translatedText)) {
            $th = $res.responseData.translatedText.Trim()
            if ($th -and -not $th.Contains("MYMEMORY WARNING")) {
                $WordObj.example_th = $th
                $json = $VocabList | ConvertTo-Json -Depth 4
                [System.IO.File]::WriteAllText($VocabPath, $json, $Utf8NoBom)
            }
        }
    } catch {}
}

function Save-State {
    param($StateObj)
    $script:CachedState = $StateObj
    $json = $StateObj | ConvertTo-Json -Depth 5
    [System.IO.File]::WriteAllText($StatePath, $json, $Utf8NoBom)
}

function Get-NextWordIds {
    param(
        [int]$Count,
        [int[]]$ExcludeIds = @(),
        [int[]]$ReadIds = @()
    )
    $exSet = New-Object 'System.Collections.Generic.HashSet[int]'
    foreach ($x in $ExcludeIds) { [void]$exSet.Add([int]$x) }
    $rdSet = New-Object 'System.Collections.Generic.HashSet[int]'
    foreach ($x in $ReadIds) { [void]$rdSet.Add([int]$x) }

    $pool = New-Object 'System.Collections.Generic.List[int]'
    foreach ($item in $VocabList) {
        $id = [int]$item.id
        if (-not $exSet.Contains($id) -and -not $rdSet.Contains($id)) {
            [void]$pool.Add($id)
        }
    }
    if ($pool.Count -lt $Count) {
        foreach ($item in $VocabList) {
            $id = [int]$item.id
            if (-not $exSet.Contains($id) -and $rdSet.Contains($id)) {
                [void]$pool.Add($id)
            }
        }
    }

    $result = New-Object 'System.Collections.Generic.List[int]'
    $limit = [Math]::Min($Count, $pool.Count)
    for ($i = 0; $i -lt $limit; $i++) {
        $idx = $Rng.Next($i, $pool.Count)
        $tmp = $pool[$i]
        $pool[$i] = $pool[$idx]
        $pool[$idx] = $tmp
        [void]$result.Add($pool[$i])
    }
    return @($result)
}

function Get-ActiveState {
    $today = (Get-Date).ToString("yyyy-MM-dd")
    if ($null -ne $script:CachedState -and $script:CachedState.current_date -eq $today) {
        return $script:CachedState
    }

    $settings = Get-Settings
    $targetCount = [Math]::Max(1, [int]$settings.words_per_day)
    $state = $script:CachedState

    if ($null -eq $state -and (Test-Path $StatePath)) {
        try {
            $raw = [System.IO.File]::ReadAllText($StatePath, $Utf8NoBom)
            if (-not [string]::IsNullOrWhiteSpace($raw)) {
                $state = $raw | ConvertFrom-Json
            }
        } catch {
            $state = $null
        }
    }

    if ($null -eq $state -or $null -eq $state.current_word_id) {
        $batch = Get-NextWordIds -Count $targetCount
        $state = [PSCustomObject]@{
            current_word_id  = $batch[0]
            current_date     = $today
            is_read          = $false
            read_ids         = @()
            today_read_ids   = @()
            today_word_ids   = $batch
            review_queue_ids = @()
            quiz_passed_ids  = @()
            quiz_done_date   = ""
        }
        Save-State $state
        return $state
    }

    $readIds = @()
    if ($null -ne $state.read_ids) { $readIds = @($state.read_ids) }

    $todayReadIds = @()
    if ($null -ne $state.today_read_ids) { $todayReadIds = @($state.today_read_ids) }
    if ($null -eq $state.PSObject.Properties["today_read_ids"]) {
        $state | Add-Member -NotePropertyName "today_read_ids" -NotePropertyValue $todayReadIds
    }

    $todayWordIds = @()
    if ($null -ne $state.today_word_ids) { $todayWordIds = @($state.today_word_ids) }
    if ($null -eq $state.PSObject.Properties["today_word_ids"]) {
        $state | Add-Member -NotePropertyName "today_word_ids" -NotePropertyValue $todayWordIds
    }

    $reviewQueueIds = @()
    if ($null -ne $state.review_queue_ids) { $reviewQueueIds = @($state.review_queue_ids) }
    if ($null -eq $state.PSObject.Properties["review_queue_ids"]) {
        $state | Add-Member -NotePropertyName "review_queue_ids" -NotePropertyValue $reviewQueueIds
    }

    $quizPassedIds = @()
    if ($null -ne $state.quiz_passed_ids) { $quizPassedIds = @($state.quiz_passed_ids) }
    if ($null -eq $state.PSObject.Properties["quiz_passed_ids"]) {
        $state | Add-Member -NotePropertyName "quiz_passed_ids" -NotePropertyValue $quizPassedIds
    }

    if ($null -eq $state.PSObject.Properties["quiz_done_date"]) {
        $state | Add-Member -NotePropertyName "quiz_done_date" -NotePropertyValue ""
    }

    $dirty = $false

    # New day handling
    if ($state.current_date -ne $today) {
        if ($state.is_read) {
            # Previous day completed -> pull from review queue first, then unread pool
            $fromReview = @($reviewQueueIds | Select-Object -First $targetCount)
            $needed = $targetCount - $fromReview.Count
            $unreadPool = @($VocabList | Where-Object { ($readIds -notcontains $_.id) -and ($fromReview -notcontains $_.id) })
            if ($unreadPool.Count -lt $needed) { $readIds = @() }
            $fresh = if ($needed -gt 0) { Get-NextWordIds -Count $needed -ExcludeIds $fromReview -ReadIds $readIds } else { @() }
            $todayWordIds = @($fromReview) + @($fresh)
        } else {
            # Previous day incomplete -> keep unread words from yesterday, then top up
            $carry = @($todayWordIds | Where-Object { $todayReadIds -notcontains $_ })
            if ($carry.Count -eq 0 -and $null -ne $state.current_word_id) {
                $carry = @([int]$state.current_word_id)
            }
            if ($carry.Count -gt $targetCount) {
                $todayWordIds = @($carry[0..($targetCount - 1)])
            } elseif ($carry.Count -lt $targetCount) {
                $more = Get-NextWordIds -Count ($targetCount - $carry.Count) -ExcludeIds $carry -ReadIds $readIds
                $todayWordIds = @($carry) + @($more)
            } else {
                $todayWordIds = $carry
            }
        }
        $todayReadIds = @()
        $quizPassedIds = @()
        $state.current_date    = $today
        $state.today_read_ids  = $todayReadIds
        $state.today_word_ids  = $todayWordIds
        $state.quiz_passed_ids = $quizPassedIds
        $state.quiz_done_date  = ""
        $state.current_word_id = $todayWordIds[0]
        $state.is_read         = $false
        $dirty = $true
    }

    # Ensure today_word_ids is populated and matches words_per_day
    if ($todayWordIds.Count -eq 0) {
        $seed = @([int]$state.current_word_id)
        if ($targetCount -gt 1) {
            $more = Get-NextWordIds -Count ($targetCount - 1) -ExcludeIds $seed -ReadIds $readIds
            $todayWordIds = $seed + $more
        } else {
            $todayWordIds = $seed
        }
        $dirty = $true
    } elseif ($todayWordIds.Count -lt $targetCount) {
        $more = Get-NextWordIds -Count ($targetCount - $todayWordIds.Count) -ExcludeIds $todayWordIds -ReadIds $readIds
        $todayWordIds = @($todayWordIds) + @($more)
        $dirty = $true
    } elseif ($todayWordIds.Count -gt $targetCount) {
        $kept = @($todayWordIds | Where-Object { $todayReadIds -contains $_ })
        $rest = @($todayWordIds | Where-Object { $todayReadIds -notcontains $_ })
        $combined = @($kept) + @($rest)
        $todayWordIds = @($combined[0..($targetCount - 1)])
        $dirty = $true
    }

    $goalMet = ($todayReadIds.Count -ge $todayWordIds.Count)
    if ($state.is_read -ne $goalMet) {
        $state.is_read = $goalMet
        $dirty = $true
    }

    $state.today_word_ids = $todayWordIds
    $state.read_ids       = $readIds
    $script:CachedState   = $state
    if ($dirty) { Save-State $state }
    return $state
}

function Set-WordReadStatus {
    param(
        [int]$WordId,
        [bool]$IsRead
    )
    $state = Get-ActiveState
    $settings = Get-Settings
    $readIds = @()
    if ($null -ne $state.read_ids) { $readIds = @($state.read_ids) }
    $todayReadIds = @()
    if ($null -ne $state.today_read_ids) { $todayReadIds = @($state.today_read_ids) }

    if ($IsRead) {
        if ($readIds -notcontains $WordId) { $readIds += $WordId }
        if ($todayReadIds -notcontains $WordId) { $todayReadIds += $WordId }
    } else {
        $readIds = @($readIds | Where-Object { $_ -ne $WordId })
        $todayReadIds = @($todayReadIds | Where-Object { $_ -ne $WordId })
    }

    $state.read_ids       = $readIds
    $state.today_read_ids = $todayReadIds
    $state.is_read        = ($todayReadIds.Count -ge $settings.words_per_day)
    Save-State $state
    return $state
}

function Update-QuizWordResult {
    param(
        [int]$WordId,
        [bool]$Correct
    )
    $state = Get-ActiveState
    $reviewQueue = @($state.review_queue_ids)
    $quizPassed  = @($state.quiz_passed_ids)

    if ($Correct) {
        if ($quizPassed -notcontains $WordId) { $quizPassed += $WordId }
        $reviewQueue = @($reviewQueue | Where-Object { $_ -ne $WordId })
    } else {
        if ($reviewQueue -notcontains $WordId) { $reviewQueue += $WordId }
        $quizPassed = @($quizPassed | Where-Object { $_ -ne $WordId })
    }

    $state.review_queue_ids = $reviewQueue
    $state.quiz_passed_ids  = $quizPassed
    Save-State $state
    return $state
}

function Test-BatchCompleted {
    param($StateObj)
    $wordIds   = @($StateObj.today_word_ids)
    $readIds   = @($StateObj.today_read_ids)
    $passedIds = @($StateObj.quiz_passed_ids)
    if ($wordIds.Count -eq 0) { return $false }
    $allRead   = (@($wordIds | Where-Object { $readIds -notcontains $_ }).Count -eq 0)
    $allPassed = (@($wordIds | Where-Object { $passedIds -notcontains $_ }).Count -eq 0)
    return ($allRead -and $allPassed)
}

function Start-NewDailyBatch {
    $today = (Get-Date).ToString("yyyy-MM-dd")
    $settings = Get-Settings
    $targetCount = [Math]::Max(1, [int]$settings.words_per_day)
    $state = Get-ActiveState

    $readIds = @($state.read_ids)
    $reviewQueue = @($state.review_queue_ids)
    $fromReview = @($reviewQueue | Select-Object -First $targetCount)
    $needed = $targetCount - $fromReview.Count

    $unreadPool = @($VocabList | Where-Object { ($readIds -notcontains $_.id) -and ($fromReview -notcontains $_.id) })
    if ($unreadPool.Count -lt $needed) { $readIds = @() }
    $fresh = if ($needed -gt 0) { Get-NextWordIds -Count $needed -ExcludeIds $fromReview -ReadIds $readIds } else { @() }
    $newBatch = @($fromReview) + @($fresh)

    $state.current_date     = $today
    $state.today_word_ids   = $newBatch
    $state.today_read_ids   = @()
    $state.quiz_passed_ids  = @()
    $state.quiz_done_date   = ""
    $state.current_word_id  = $newBatch[0]
    $state.is_read          = $false
    $state.read_ids         = $readIds
    Save-State $state
    return $state
}

function Apply-WindowPosition {
    param($Window, [string]$Position)
    $workArea = [System.Windows.SystemParameters]::WorkArea
    $margin = 16
    switch ($Position) {
        "BottomRight" {
            $Window.WindowStartupLocation = [System.Windows.WindowStartupLocation]::Manual
            $Window.Left = $workArea.Right - $Window.ActualWidth - $margin
            $Window.Top  = $workArea.Bottom - $Window.ActualHeight - $margin
        }
        "TopRight" {
            $Window.WindowStartupLocation = [System.Windows.WindowStartupLocation]::Manual
            $Window.Left = $workArea.Right - $Window.ActualWidth - $margin
            $Window.Top  = $workArea.Top + $margin
        }
        default {
            $Window.WindowStartupLocation = [System.Windows.WindowStartupLocation]::Manual
            $Window.Left = $workArea.Left + (($workArea.Width - $Window.ActualWidth) / 2)
            $Window.Top  = $workArea.Top + (($workArea.Height - $Window.ActualHeight) / 2)
        }
    }
}

function Show-SettingsWindow {
    if ($null -ne $script:SettingsWindow) {
        try {
            $script:SettingsWindow.Activate() | Out-Null
            return
        } catch {
            $script:SettingsWindow = $null
        }
    }

    $settings = Get-Settings
    $isStartup = Test-Path $StartupShortcutPath

    [xml]$settingsXaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Daily Vocab - Settings"
        Width="460"
        SizeToContent="Height"
        WindowStyle="None"
        AllowsTransparency="True"
        Background="Transparent"
        Topmost="True"
        WindowStartupLocation="CenterScreen"
        ShowInTaskbar="True">
    <Window.Resources>
        <Style TargetType="Button">
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Button">
                        <Border x:Name="BtnBorder"
                                Background="{TemplateBinding Background}"
                                BorderBrush="{TemplateBinding BorderBrush}"
                                BorderThickness="{TemplateBinding BorderThickness}"
                                CornerRadius="8"
                                Padding="{TemplateBinding Padding}">
                            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="BtnBorder" Property="Opacity" Value="0.88"/>
                            </Trigger>
                            <Trigger Property="IsPressed" Value="True">
                                <Setter TargetName="BtnBorder" Property="Opacity" Value="0.72"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
        <Style TargetType="ScrollBar">
            <Setter Property="Width" Value="8"/>
            <Setter Property="MinWidth" Value="8"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="ScrollBar">
                        <Border Background="#0F172A" CornerRadius="4" Margin="4,0,0,0">
                            <Track x:Name="PART_Track" IsDirectionReversed="True">
                                <Track.Thumb>
                                    <Thumb>
                                        <Thumb.Template>
                                            <ControlTemplate TargetType="Thumb">
                                                <Border x:Name="ThumbBorder" Background="#475569" CornerRadius="4"/>
                                                <ControlTemplate.Triggers>
                                                    <Trigger Property="IsMouseOver" Value="True">
                                                        <Setter TargetName="ThumbBorder" Property="Background" Value="#64748B"/>
                                                    </Trigger>
                                                </ControlTemplate.Triggers>
                                            </ControlTemplate>
                                        </Thumb.Template>
                                    </Thumb>
                                </Track.Thumb>
                            </Track>
                        </Border>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
    </Window.Resources>
    <Border Background="#1E293B"
            BorderBrush="#334155"
            BorderThickness="1.5"
            CornerRadius="16"
            Padding="24"
            Margin="12">
        <Border.Effect>
            <DropShadowEffect Color="#000000" BlurRadius="20" ShadowDepth="4" Opacity="0.5"/>
        </Border.Effect>
        <StackPanel>
            <Grid Margin="0,0,0,18">
                <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                    <Border Background="#0F172A" CornerRadius="8" Padding="10,5" Margin="0,0,10,0">
                        <TextBlock Text="SETTINGS" Foreground="#38BDF8" FontSize="12" FontWeight="Bold" FontFamily="Segoe UI"/>
                    </Border>
                    <TextBlock Text="ตั้งค่าโปรแกรม" Foreground="#F8FAFC" FontSize="18" FontWeight="Bold" FontFamily="Segoe UI" VerticalAlignment="Center"/>
                </StackPanel>
                <Button x:Name="CloseSettingsBtn" Content="✕" Width="32" Height="32" HorizontalAlignment="Right"
                        Background="#0F172A" Foreground="#94A3B8" BorderThickness="0" FontSize="14" FontWeight="Bold" Cursor="Hand"/>
            </Grid>

            <!-- Interval -->
            <TextBlock Text="ระยะเวลาเด้งแจ้งเตือน (นาที)" Foreground="#CBD5E1" FontSize="14" FontWeight="SemiBold" FontFamily="Segoe UI" Margin="0,0,0,6"/>
            <Grid Margin="0,0,0,14">
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="*"/>
                    <ColumnDefinition Width="Auto"/>
                </Grid.ColumnDefinitions>
                <TextBox x:Name="IntervalBox" Height="36" Padding="10,6" FontSize="15" FontFamily="Segoe UI"
                         Background="#0F172A" Foreground="#F8FAFC" BorderBrush="#334155" BorderThickness="1" VerticalContentAlignment="Center"/>
                <TextBlock Grid.Column="1" Text="นาที" Foreground="#94A3B8" FontSize="13" FontFamily="Segoe UI" VerticalAlignment="Center" Margin="10,0,0,0"/>
            </Grid>

            <!-- Words Per Day -->
            <TextBlock Text="จำนวนคำเป้าหมายต่อวัน (คำ)" Foreground="#CBD5E1" FontSize="14" FontWeight="SemiBold" FontFamily="Segoe UI" Margin="0,0,0,6"/>
            <Grid Margin="0,0,0,14">
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="*"/>
                    <ColumnDefinition Width="Auto"/>
                </Grid.ColumnDefinitions>
                <TextBox x:Name="WordsPerDayBox" Height="36" Padding="10,6" FontSize="15" FontFamily="Segoe UI"
                         Background="#0F172A" Foreground="#F8FAFC" BorderBrush="#334155" BorderThickness="1" VerticalContentAlignment="Center"/>
                <TextBlock Grid.Column="1" Text="คำ/วัน" Foreground="#94A3B8" FontSize="13" FontFamily="Segoe UI" VerticalAlignment="Center" Margin="10,0,0,0"/>
            </Grid>

            <!-- Font Scale -->
            <TextBlock Text="ขนาดหน้าต่างและตัวอักษร" Foreground="#CBD5E1" FontSize="14" FontWeight="SemiBold" FontFamily="Segoe UI" Margin="0,0,0,6"/>
            <ComboBox x:Name="FontScaleCombo" Height="36" FontSize="14" FontFamily="Segoe UI" Margin="0,0,0,14">
                <ComboBoxItem Tag="Normal" Content="ปกติ (Normal)"/>
                <ComboBoxItem Tag="Large" Content="ใหญ่ - แนะนำ (Large)"/>
                <ComboBoxItem Tag="ExtraLarge" Content="ใหญ่มาก (Extra Large)"/>
            </ComboBox>

            <!-- Window Position -->
            <TextBlock Text="ตำแหน่งหน้าต่างที่เด้ง" Foreground="#CBD5E1" FontSize="14" FontWeight="SemiBold" FontFamily="Segoe UI" Margin="0,0,0,6"/>
            <ComboBox x:Name="PositionCombo" Height="36" FontSize="14" FontFamily="Segoe UI" Margin="0,0,0,14">
                <ComboBoxItem Tag="CenterScreen" Content="กลางหน้าจอ (Center Screen)"/>
                <ComboBoxItem Tag="BottomRight" Content="มุมขวาล่าง (Bottom Right)"/>
                <ComboBoxItem Tag="TopRight" Content="มุมขวาบน (Top Right)"/>
            </ComboBox>

            <!-- Speech Rate -->
            <TextBlock Text="ความเร็วเสียงอ่านภาษาอังกฤษ" Foreground="#CBD5E1" FontSize="14" FontWeight="SemiBold" FontFamily="Segoe UI" Margin="0,0,0,6"/>
            <ComboBox x:Name="SpeechRateCombo" Height="36" FontSize="14" FontFamily="Segoe UI" Margin="0,0,0,14">
                <ComboBoxItem Tag="-2" Content="ช้า (Slow)"/>
                <ComboBoxItem Tag="0" Content="ปกติ (Normal)"/>
                <ComboBoxItem Tag="2" Content="เร็ว (Fast)"/>
            </ComboBox>

            <!-- Toggles -->
            <CheckBox x:Name="AutoSpeakCheck" Margin="0,4,0,10" Cursor="Hand">
                <TextBlock Text="อ่านออกเสียงอัตโนมัติทุกครั้งที่เด้ง" Foreground="#F1F5F9" FontSize="14" FontFamily="Segoe UI" Margin="4,0,0,0"/>
            </CheckBox>

            <CheckBox x:Name="TopmostCheck" Margin="0,0,0,10" Cursor="Hand">
                <TextBlock Text="แสดงหน้าต่างอยู่บนสุดเสมอ (Always on Top)" Foreground="#F1F5F9" FontSize="14" FontFamily="Segoe UI" Margin="4,0,0,0"/>
            </CheckBox>

            <CheckBox x:Name="StartupCheck" Margin="0,0,0,20" Cursor="Hand">
                <TextBlock Text="เปิดโปรแกรมอัตโนมัติเมื่อเปิดเครื่อง Windows" Foreground="#F1F5F9" FontSize="14" FontFamily="Segoe UI" Margin="4,0,0,0"/>
            </CheckBox>

            <!-- Action Buttons -->
            <Grid>
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="*"/>
                    <ColumnDefinition Width="Auto"/>
                    <ColumnDefinition Width="Auto"/>
                </Grid.ColumnDefinitions>
                <Button x:Name="CancelBtn" Grid.Column="1" Content="ยกเลิก" Padding="18,9" Margin="0,0,10,0"
                        Background="#334155" Foreground="#F8FAFC" BorderThickness="0" FontSize="14" FontWeight="SemiBold" FontFamily="Segoe UI" Cursor="Hand"/>
                <Button x:Name="SaveBtn" Grid.Column="2" Padding="20,9"
                        Background="#0284C7" Foreground="#FFFFFF" BorderThickness="0" FontSize="14" FontWeight="Bold" FontFamily="Segoe UI" Cursor="Hand">
                    <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                        <Viewbox Width="16" Height="16" Margin="0,0,7,0">
                            <Canvas Width="24" Height="24">
                                <Path Fill="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}" Data="M9,16.17L4.83,12L3.41,13.41L9,19L21,7L19.59,5.59L9,16.17Z"/>
                            </Canvas>
                        </Viewbox>
                        <TextBlock Text="บันทึกการตั้งค่า" VerticalAlignment="Center"/>
                    </StackPanel>
                </Button>
            </Grid>
        </StackPanel>
    </Border>
</Window>
"@

    $reader = New-Object System.Xml.XmlNodeReader $settingsXaml
    $win = [Windows.Markup.XamlReader]::Load($reader)

    $intervalBox     = $win.FindName("IntervalBox")
    $wordsPerDayBox  = $win.FindName("WordsPerDayBox")
    $fontScaleCombo  = $win.FindName("FontScaleCombo")
    $positionCombo   = $win.FindName("PositionCombo")
    $speechRateCombo = $win.FindName("SpeechRateCombo")
    $autoSpeakCheck  = $win.FindName("AutoSpeakCheck")
    $topmostCheck    = $win.FindName("TopmostCheck")
    $startupCheck    = $win.FindName("StartupCheck")
    $saveBtn         = $win.FindName("SaveBtn")
    $cancelBtn       = $win.FindName("CancelBtn")
    $closeBtn        = $win.FindName("CloseSettingsBtn")

    $intervalBox.Text    = $settings.interval_minutes.ToString()
    $wordsPerDayBox.Text = $settings.words_per_day.ToString()
    $autoSpeakCheck.IsChecked = [bool]$settings.auto_speak
    $topmostCheck.IsChecked   = [bool]$settings.topmost
    $startupCheck.IsChecked   = [bool]$isStartup

    foreach ($item in $fontScaleCombo.Items) {
        if ($item.Tag -eq $settings.font_scale) { $fontScaleCombo.SelectedItem = $item; break }
    }
    foreach ($item in $positionCombo.Items) {
        if ($item.Tag -eq $settings.window_position) { $positionCombo.SelectedItem = $item; break }
    }
    foreach ($item in $speechRateCombo.Items) {
        if ([int]$item.Tag -eq [int]$settings.speech_rate) { $speechRateCombo.SelectedItem = $item; break }
    }

    $cancelAction = { $win.Close() }
    $cancelBtn.Add_Click($cancelAction)
    $closeBtn.Add_Click($cancelAction)

    $win.Add_MouseLeftButtonDown({
        if ($_.LeftButton -eq [System.Windows.Input.MouseButtonState]::Pressed) {
            $win.DragMove()
        }
    })

    $saveBtn.Add_Click({
        $parsedMin = 0
        if (-not [int]::TryParse($intervalBox.Text.Trim(), [ref]$parsedMin) -or $parsedMin -lt 1) {
            [System.Windows.Forms.MessageBox]::Show("กรุณากรอกจำนวนนาทีเป็นตัวเลขตั้งแต่ 1 ขึ้นไปครับ", "ค่าไม่ถูกต้อง") | Out-Null
            return
        }

        $parsedWords = 0
        if (-not [int]::TryParse($wordsPerDayBox.Text.Trim(), [ref]$parsedWords) -or $parsedWords -lt 1) {
            [System.Windows.Forms.MessageBox]::Show("กรุณากรอกจำนวนคำต่อวันเป็นตัวเลขตั้งแต่ 1 ขึ้นไปครับ", "ค่าไม่ถูกต้อง") | Out-Null
            return
        }

        $newSettings = [PSCustomObject]@{
            interval_minutes = $parsedMin
            words_per_day    = $parsedWords
            auto_speak       = [bool]$autoSpeakCheck.IsChecked
            speech_rate      = [int]$speechRateCombo.SelectedItem.Tag
            window_position  = [string]$positionCombo.SelectedItem.Tag
            font_scale       = [string]$fontScaleCombo.SelectedItem.Tag
            topmost          = [bool]$topmostCheck.IsChecked
        }

        Save-Settings $newSettings
        Set-StartupShortcut -Enabled ([bool]$startupCheck.IsChecked)

        # Re-evaluate today's goal completion when words_per_day changes
        $st = Get-ActiveState
        $st.is_read = (@($st.today_read_ids).Count -ge $parsedWords)
        Save-State $st

        if ($null -ne $script:Timer) {
            $script:Timer.Interval = $newSettings.interval_minutes * 60 * 1000
        }
        $Speech.Rate = $newSettings.speech_rate

        $win.Close()

        # Re-render active popup if currently open so new size/position applies immediately
        if ($null -ne $script:SettingsWindow) {
        try {
            $script:SettingsWindow.Activate() | Out-Null
            return
        } catch {
            $script:SettingsWindow = $null
        }
    }

    if ($null -ne $script:ActiveWindow) {
            $script:ActiveWindow.Close()
            Show-VocabPopup -OnlyIfUnread $false
        }
    })

    $win.Add_Closed({ $script:SettingsWindow = $null })
    if ($null -ne $script:ActiveWindow) {
        $win.Owner = $script:ActiveWindow
        $win.WindowStartupLocation = [System.Windows.WindowStartupLocation]::CenterOwner
    }
    $script:SettingsWindow = $win
    $win.ShowDialog() | Out-Null
}

function Show-QuizWindow {
    param([array]$QuizWords)

    if ($null -eq $QuizWords -or $QuizWords.Count -eq 0) {
        [System.Windows.Forms.MessageBox]::Show("ยังไม่มีคำศัพท์ที่กดอ่านแล้วในวันนี้ครับ", "แบบทดสอบประจำวัน") | Out-Null
        return
    }

    $settings = Get-Settings
    $scale = switch ($settings.font_scale) {
        "Normal"     { 0.85 }
        "ExtraLarge" { 1.2 }
        default      { 1.0 }
    }
    $winWidth     = [Math]::Round(620 * $scale)
    $winHeight    = [Math]::Round(610 * $scale)
    $wordFontSize = [Math]::Round(36 * $scale)
    $ctrlFontSize = [Math]::Round(16 * $scale)
    $topmostStr   = if ($settings.topmost) { "True" } else { "False" }

    [xml]$quizXaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Daily Vocab - Quiz"
        Width="$winWidth"
        Height="$winHeight"
        WindowStyle="None"
        AllowsTransparency="True"
        Background="Transparent"
        Topmost="$topmostStr"
        WindowStartupLocation="CenterScreen"
        ShowInTaskbar="True">
    <Window.Resources>
        <Style TargetType="Button">
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Button">
                        <Border x:Name="BtnBorder"
                                Background="{TemplateBinding Background}"
                                BorderBrush="{TemplateBinding BorderBrush}"
                                BorderThickness="{TemplateBinding BorderThickness}"
                                CornerRadius="8"
                                Padding="{TemplateBinding Padding}">
                            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="BtnBorder" Property="Opacity" Value="0.88"/>
                            </Trigger>
                            <Trigger Property="IsPressed" Value="True">
                                <Setter TargetName="BtnBorder" Property="Opacity" Value="0.72"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
        <Style TargetType="ScrollBar">
            <Setter Property="Width" Value="8"/>
            <Setter Property="MinWidth" Value="8"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="ScrollBar">
                        <Border Background="#0F172A" CornerRadius="4" Margin="4,0,0,0">
                            <Track x:Name="PART_Track" IsDirectionReversed="True">
                                <Track.Thumb>
                                    <Thumb>
                                        <Thumb.Template>
                                            <ControlTemplate TargetType="Thumb">
                                                <Border x:Name="ThumbBorder" Background="#475569" CornerRadius="4"/>
                                                <ControlTemplate.Triggers>
                                                    <Trigger Property="IsMouseOver" Value="True">
                                                        <Setter TargetName="ThumbBorder" Property="Background" Value="#64748B"/>
                                                    </Trigger>
                                                </ControlTemplate.Triggers>
                                            </ControlTemplate>
                                        </Thumb.Template>
                                    </Thumb>
                                </Track.Thumb>
                            </Track>
                        </Border>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
    </Window.Resources>
    <Border Background="#1E293B"
            BorderBrush="#334155"
            BorderThickness="1.5"
            CornerRadius="16"
            Padding="28"
            Margin="14">
        <Border.Effect>
            <DropShadowEffect Color="#000000" BlurRadius="22" ShadowDepth="5" Opacity="0.5"/>
        </Border.Effect>
        <Grid>
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="*"/>
            </Grid.RowDefinitions>

            <!-- Header -->
            <Grid Grid.Row="0" Margin="0,0,0,18">
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="*"/>
                    <ColumnDefinition Width="Auto"/>
                    <ColumnDefinition Width="Auto"/>
                </Grid.ColumnDefinitions>
                <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                    <Border Background="#0F172A" CornerRadius="8" Padding="10,5">
                        <TextBlock Text="DAILY QUIZ" Foreground="#38BDF8" FontSize="12" FontWeight="Bold" FontFamily="Segoe UI"/>
                    </Border>
                    <TextBlock x:Name="QuizProgressText" Text="ข้อ 1 / 1" Foreground="#CBD5E1" FontSize="14" FontWeight="SemiBold" FontFamily="Segoe UI" VerticalAlignment="Center" Margin="12,0,0,0"/>
                </StackPanel>
                <Border Grid.Column="1" Background="#0F172A" CornerRadius="8" Padding="10,5" Margin="0,0,10,0" VerticalAlignment="Center">
                    <TextBlock x:Name="QuizScoreText" Text="ถูก: 0  |  ผิด: 0" Foreground="#CBD5E1" FontSize="13" FontWeight="Bold" FontFamily="Segoe UI"/>
                </Border>
                <Button x:Name="QuizCloseTopBtn" Grid.Column="2" Content="✕" Width="32" Height="32"
                        Background="#0F172A" Foreground="#94A3B8" BorderThickness="0" FontSize="14" FontWeight="Bold" Cursor="Hand"/>
            </Grid>

            <!-- Question View -->
            <Grid x:Name="QuizQuestionPanel" Grid.Row="1" Visibility="Visible">
                <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="*"/>
                    <RowDefinition Height="Auto"/>
                </Grid.RowDefinitions>

                <Grid Grid.Row="0" Margin="0,0,0,12">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    <TextBlock x:Name="QuizWordText" Text="word" Foreground="#F8FAFC" FontSize="$wordFontSize" FontWeight="Bold" FontFamily="Segoe UI" TextWrapping="Wrap" VerticalAlignment="Center"/>
                    <Button x:Name="QuizSpeakBtn" Grid.Column="1" Padding="14,8" VerticalAlignment="Center"
                            Background="#334155" Foreground="#F8FAFC" BorderThickness="0" FontSize="14" FontWeight="SemiBold" FontFamily="Segoe UI" Cursor="Hand">
                        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                            <Viewbox Width="16" Height="16" Margin="0,0,7,0">
                                <Canvas Width="24" Height="24">
                                    <Path Fill="#F8FAFC" Data="M3,9V15H7L12,20V4L7,9H3M16.5,12C16.5,10.23 15.48,8.71 14,7.97V16.02C15.48,15.29 16.5,13.77 16.5,12M14,3.23V5.29C16.89,6.15 19,8.83 19,12C19,15.17 16.89,17.85 14,18.71V20.77C18.01,19.86 21,16.28 21,12C21,7.72 18.01,4.14 14,3.23Z"/>
                                </Canvas>
                            </Viewbox>
                            <TextBlock Text="ฟังเสียง" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                </Grid>

                <TextBlock Grid.Row="1" Text="เลือกความหมายภาษาไทยที่ถูกต้อง:" Foreground="#94A3B8" FontSize="$ctrlFontSize" FontFamily="Segoe UI" Margin="0,0,0,12"/>

                <StackPanel Grid.Row="2" VerticalAlignment="Top">
                    <StackPanel.Resources>
                        <Style TargetType="Button">
                            <Setter Property="Template">
                                <Setter.Value>
                                    <ControlTemplate TargetType="Button">
                                        <Border Background="{TemplateBinding Background}"
                                                BorderBrush="{TemplateBinding BorderBrush}"
                                                BorderThickness="{TemplateBinding BorderThickness}"
                                                CornerRadius="10"
                                                Padding="{TemplateBinding Padding}">
                                            <ContentPresenter HorizontalAlignment="Left" VerticalAlignment="Center"/>
                                        </Border>
                                    </ControlTemplate>
                                </Setter.Value>
                            </Setter>
                        </Style>
                    </StackPanel.Resources>
                    <Button x:Name="ChoiceBtn0" Padding="16,12" Margin="0,0,0,10" HorizontalContentAlignment="Left" Background="#0F172A" Foreground="#F1F5F9" BorderBrush="#334155" BorderThickness="1.5" Cursor="Hand">
                        <TextBlock x:Name="ChoiceTxt0" Text="A" FontSize="$ctrlFontSize" FontFamily="Segoe UI" TextWrapping="Wrap"/>
                    </Button>
                    <Button x:Name="ChoiceBtn1" Padding="16,12" Margin="0,0,0,10" HorizontalContentAlignment="Left" Background="#0F172A" Foreground="#F1F5F9" BorderBrush="#334155" BorderThickness="1.5" Cursor="Hand">
                        <TextBlock x:Name="ChoiceTxt1" Text="B" FontSize="$ctrlFontSize" FontFamily="Segoe UI" TextWrapping="Wrap"/>
                    </Button>
                    <Button x:Name="ChoiceBtn2" Padding="16,12" Margin="0,0,0,10" HorizontalContentAlignment="Left" Background="#0F172A" Foreground="#F1F5F9" BorderBrush="#334155" BorderThickness="1.5" Cursor="Hand">
                        <TextBlock x:Name="ChoiceTxt2" Text="C" FontSize="$ctrlFontSize" FontFamily="Segoe UI" TextWrapping="Wrap"/>
                    </Button>
                    <Button x:Name="ChoiceBtn3" Padding="16,12" Margin="0,0,0,10" HorizontalContentAlignment="Left" Background="#0F172A" Foreground="#F1F5F9" BorderBrush="#334155" BorderThickness="1.5" Cursor="Hand">
                        <TextBlock x:Name="ChoiceTxt3" Text="D" FontSize="$ctrlFontSize" FontFamily="Segoe UI" TextWrapping="Wrap"/>
                    </Button>
                </StackPanel>

                <Grid Grid.Row="3">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    <TextBlock x:Name="QuizFeedbackText" Text="" Foreground="#FDE68A" FontSize="$ctrlFontSize" FontWeight="SemiBold" FontFamily="Segoe UI" VerticalAlignment="Center"/>
                    <Button x:Name="QuizActionBtn" Grid.Column="1" Content="ยืนยันคำตอบ" Padding="20,10" Visibility="Visible"
                            Background="#334155" Foreground="#94A3B8" BorderThickness="0" FontSize="$ctrlFontSize" FontWeight="Bold" FontFamily="Segoe UI" Cursor="Hand"/>
                </Grid>
            </Grid>

            <!-- Result View -->
            <Grid x:Name="QuizResultPanel" Grid.Row="1" Visibility="Collapsed">
                <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="*"/>
                    <RowDefinition Height="Auto"/>
                </Grid.RowDefinitions>

                <StackPanel Grid.Row="0" Margin="0,0,0,14">
                    <TextBlock x:Name="QuizFinalScoreText" Text="คุณได้ 0 / 0 คะแนน" Foreground="#F8FAFC" FontSize="28" FontWeight="Bold" FontFamily="Segoe UI"/>
                    <TextBlock x:Name="QuizFinalSubText" Text="" Foreground="#38BDF8" FontSize="$ctrlFontSize" FontFamily="Segoe UI" Margin="0,6,0,0"/>
                </StackPanel>

                <ScrollViewer Grid.Row="1" VerticalScrollBarVisibility="Auto" Margin="0,0,0,16">
                    <StackPanel x:Name="QuizMissedPanel"/>
                </ScrollViewer>

                <Grid Grid.Row="2">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="Auto"/>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="Auto"/>
                        <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    <Button x:Name="QuizRetestMissedBtn" Grid.Column="0" Padding="16,10" Visibility="Collapsed"
                            Background="#B91C1C" Foreground="#FFFFFF" BorderThickness="0" FontSize="$ctrlFontSize" FontWeight="Bold" FontFamily="Segoe UI" Cursor="Hand">
                        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                            <Viewbox Width="16" Height="16" Margin="0,0,7,0">
                                <Canvas Width="24" Height="24">
                                    <Path Fill="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}" Data="M17.65,6.35C16.2,4.9 14.21,4 12,4A8,8 0 0,0 4,12A8,8 0 0,0 12,20C15.73,20 18.84,17.45 19.73,14H17.65C16.83,16.33 14.61,18 12,18A6,6 0 0,1 6,12A6,6 0 0,1 12,6C13.66,6 15.14,6.69 16.22,7.78L13,11H20V4L17.65,6.35Z"/>
                                </Canvas>
                            </Viewbox>
                            <TextBlock x:Name="QuizRetestText" Text="สอบซ้ำคำที่ผิด" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                    <Button x:Name="QuizNewBatchBtn" Grid.Column="0" Padding="18,10" Visibility="Collapsed"
                            Background="#059669" Foreground="#FFFFFF" BorderThickness="0" FontSize="$ctrlFontSize" FontWeight="Bold" FontFamily="Segoe UI" Cursor="Hand">
                        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                            <Viewbox Width="16" Height="16" Margin="0,0,7,0">
                                <Canvas Width="24" Height="24">
                                    <Path Fill="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}" Data="M4,18L12.5,12L4,6V18M13,6V18L21.5,12L13,6Z"/>
                                </Canvas>
                            </Viewbox>
                            <TextBlock Text="เริ่มชุดใหม่" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                    <Button x:Name="QuizRetryBtn" Grid.Column="2" Padding="16,10" Margin="0,0,10,0"
                            Background="#334155" Foreground="#F8FAFC" BorderThickness="0" FontSize="$ctrlFontSize" FontWeight="SemiBold" FontFamily="Segoe UI" Cursor="Hand">
                        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                            <Viewbox Width="16" Height="16" Margin="0,0,7,0">
                                <Canvas Width="24" Height="24">
                                    <Path Fill="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}" Data="M12,5V1L7,6L12,11V7A6,6 0 0,1 18,13A6,6 0 0,1 12,19A6,6 0 0,1 6,13H4A8,8 0 0,0 12,21A8,8 0 0,0 20,13A8,8 0 0,0 12,5Z"/>
                                </Canvas>
                            </Viewbox>
                            <TextBlock Text="ทำใหม่ทั้งหมด" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                    <Button x:Name="QuizDoneBtn" Grid.Column="3" Content="ปิด" Padding="22,10"
                            Background="#0284C7" Foreground="#FFFFFF" BorderThickness="0" FontSize="$ctrlFontSize" FontWeight="Bold" FontFamily="Segoe UI" Cursor="Hand"/>
                </Grid>
            </Grid>
        </Grid>
    </Border>
</Window>
"@

    $reader = New-Object System.Xml.XmlNodeReader $quizXaml
    $qWin = [Windows.Markup.XamlReader]::Load($reader)
    $bc = New-Object System.Windows.Media.BrushConverter

    $progressText   = $qWin.FindName("QuizProgressText")
    $scoreText      = $qWin.FindName("QuizScoreText")
    $questionPanel  = $qWin.FindName("QuizQuestionPanel")
    $resultPanel    = $qWin.FindName("QuizResultPanel")
    $wordTxt         = $qWin.FindName("QuizWordText")
    $speakBtn        = $qWin.FindName("QuizSpeakBtn")
    $feedbackTxt     = $qWin.FindName("QuizFeedbackText")
    $actionBtn       = $qWin.FindName("QuizActionBtn")
    $finalScoreTxt   = $qWin.FindName("QuizFinalScoreText")
    $finalSubTxt     = $qWin.FindName("QuizFinalSubText")
    $missedPanel     = $qWin.FindName("QuizMissedPanel")
    $retestMissedBtn = $qWin.FindName("QuizRetestMissedBtn")
    $retestText      = $qWin.FindName("QuizRetestText")
    $newBatchBtn     = $qWin.FindName("QuizNewBatchBtn")
    $retryBtn        = $qWin.FindName("QuizRetryBtn")
    $doneBtn         = $qWin.FindName("QuizDoneBtn")
    $closeTopBtn     = $qWin.FindName("QuizCloseTopBtn")

    $choiceBtns = @(
        $qWin.FindName("ChoiceBtn0"),
        $qWin.FindName("ChoiceBtn1"),
        $qWin.FindName("ChoiceBtn2"),
        $qWin.FindName("ChoiceBtn3")
    )
    $choiceTxts = @(
        $qWin.FindName("ChoiceTxt0"),
        $qWin.FindName("ChoiceTxt1"),
        $qWin.FindName("ChoiceTxt2"),
        $qWin.FindName("ChoiceTxt3")
    )

    $qState = [PSCustomObject]@{
        questions     = @($QuizWords | Get-Random -Count $QuizWords.Count)
        index         = 0
        score         = 0
        wrongCount    = 0
        selectedIndex = -1
        answered      = $false
        correctIndex  = 0
        missed        = @()
    }

    $loadQuestion = {
        $q = $qState.questions[$qState.index]
        $qState.answered      = $false
        $qState.selectedIndex = -1
        $progressText.Text    = "ข้อ $($qState.index + 1) / $($qState.questions.Count)"
        $scoreText.Text       = "ถูก: $($qState.score)  |  ผิด: $($qState.wrongCount)"
        $wordTxt.Text         = $q.word
        $feedbackTxt.Text     = "คลิกเลือกคำตอบ แล้วกดยืนยัน"
        $feedbackTxt.Foreground = $bc.ConvertFromString("#94A3B8")
        $actionBtn.Content    = "ยืนยันคำตอบ"
        $actionBtn.Background = $bc.ConvertFromString("#334155")
        $actionBtn.Foreground = $bc.ConvertFromString("#94A3B8")

        $distractors = @()
        $usedMeanings = @($q.meaning_th)
        $attempts = 0
        while ($distractors.Count -lt 3 -and $attempts -lt 100) {
            $attempts++
            $cand = $VocabList[$Rng.Next(0, $VocabList.Count)]
            if ($cand.id -ne $q.id -and ($usedMeanings -notcontains $cand.meaning_th)) {
                $distractors += $cand
                $usedMeanings += $cand.meaning_th
            }
        }
        $options = @($q) + $distractors
        $options = @($options | Get-Random -Count $options.Count)

        for ($k = 0; $k -lt 4; $k++) {
            $choiceTxts[$k].Text        = $options[$k].meaning_th
            $choiceBtns[$k].Tag         = $k
            $choiceBtns[$k].Cursor      = [System.Windows.Input.Cursors]::Hand
            $choiceBtns[$k].Background  = $bc.ConvertFromString("#0F172A")
            $choiceBtns[$k].BorderBrush = $bc.ConvertFromString("#334155")
            if ($options[$k].id -eq $q.id) {
                $qState.correctIndex = $k
            }
        }
    }

    $showResults = {
        $questionPanel.Visibility = [System.Windows.Visibility]::Collapsed
        $resultPanel.Visibility   = [System.Windows.Visibility]::Visible
        $total = $qState.questions.Count
        $finalScoreTxt.Text = "คุณได้ $($qState.score) / $total คะแนน"

        $missedPanel.Children.Clear()
        $retestMissedBtn.Visibility = [System.Windows.Visibility]::Collapsed
        $newBatchBtn.Visibility     = [System.Windows.Visibility]::Collapsed

        if ($qState.missed.Count -gt 0) {
            $finalSubTxt.Text       = "ยังมีคำที่ตอบผิด $($qState.missed.Count) คำ — ทบทวนความหมายที่ถูกต้องแล้วกดสอบซ้ำได้ครับ"
            $finalSubTxt.Foreground = $bc.ConvertFromString("#FCA5A5")
            $retestText.Text            = "สอบซ้ำคำที่ผิด ($($qState.missed.Count))"
            $retestMissedBtn.Visibility = [System.Windows.Visibility]::Visible

            foreach ($mw in $qState.missed) {
                $card = New-Object System.Windows.Controls.Border
                $card.Background      = $bc.ConvertFromString("#450A0A")
                $card.BorderBrush     = $bc.ConvertFromString("#EF4444")
                $card.BorderThickness = New-Object System.Windows.Thickness(1.5)
                $card.CornerRadius    = New-Object System.Windows.CornerRadius(10)
                $card.Padding         = New-Object System.Windows.Thickness(14, 10, 14, 10)
                $card.Margin          = New-Object System.Windows.Thickness(0, 0, 0, 8)

                $sp = New-Object System.Windows.Controls.StackPanel
                $t1 = New-Object System.Windows.Controls.TextBlock
                $t1.Text       = "$($mw.word)  ($($mw.reading_th))"
                $t1.Foreground = $bc.ConvertFromString("#FECACA")
                $t1.FontSize   = $ctrlFontSize
                $t1.FontWeight = [System.Windows.FontWeights]::Bold
                $t1.FontFamily = New-Object System.Windows.Media.FontFamily("Segoe UI")

                $t2 = New-Object System.Windows.Controls.TextBlock
                $t2.Text         = "ความหมายที่ถูกต้อง: $($mw.meaning_th)"
                $t2.Foreground   = $bc.ConvertFromString("#F8FAFC")
                $t2.FontSize     = 14
                $t2.FontFamily   = New-Object System.Windows.Media.FontFamily("Segoe UI")
                $t2.TextWrapping = [System.Windows.TextWrapping]::Wrap
                $t2.Margin       = New-Object System.Windows.Thickness(0, 3, 0, 0)

                $sp.Children.Add($t1) | Out-Null
                $sp.Children.Add($t2) | Out-Null
                $card.Child = $sp
                $missedPanel.Children.Add($card) | Out-Null
            }
        } else {
            $stNow = Get-ActiveState
            if (Test-BatchCompleted -StateObj $stNow) {
                $finalSubTxt.Text       = "สอบผ่านครบทุกคำแล้ว! สามารถกดเริ่มชุดใหม่ได้เลย"
                $finalSubTxt.Foreground = $bc.ConvertFromString("#6EE7B7")
                $newBatchBtn.Visibility = [System.Windows.Visibility]::Visible
            } else {
                $finalSubTxt.Text       = "ตอบถูกครบทุกข้อในรอบนี้! (กลับไปอ่านคำที่เหลือให้ครบเพื่อเริ่มชุดใหม่)"
                $finalSubTxt.Foreground = $bc.ConvertFromString("#6EE7B7")
            }
        }
    }

    foreach ($btn in $choiceBtns) {
        $btn.Add_Click({
            param($s, $e)
            if ($qState.answered) { return }
            $picked = [int]$s.Tag
            $qState.selectedIndex = $picked

            for ($k = 0; $k -lt 4; $k++) {
                if ($k -eq $picked) {
                    $choiceBtns[$k].Background  = $bc.ConvertFromString("#1E3A8A")
                    $choiceBtns[$k].BorderBrush = $bc.ConvertFromString("#38BDF8")
                } else {
                    $choiceBtns[$k].Background  = $bc.ConvertFromString("#0F172A")
                    $choiceBtns[$k].BorderBrush = $bc.ConvertFromString("#334155")
                }
            }
            $feedbackTxt.Text       = "เลือกข้อ $($picked + 1) แล้ว — กดยืนยันคำตอบ"
            $feedbackTxt.Foreground = $bc.ConvertFromString("#38BDF8")
            $actionBtn.Background   = $bc.ConvertFromString("#0284C7")
            $actionBtn.Foreground   = $bc.ConvertFromString("#FFFFFF")
        })
    }

    $actionBtn.Add_Click({
        if (-not $qState.answered) {
            if ($qState.selectedIndex -lt 0) {
                $feedbackTxt.Text       = "กรุณาเลือกคำตอบก่อนกดยืนยันครับ"
                $feedbackTxt.Foreground = $bc.ConvertFromString("#FDE68A")
                return
            }

            $qState.answered = $true
            $picked  = $qState.selectedIndex
            $correct = $qState.correctIndex
            $curWord = $qState.questions[$qState.index]

            foreach ($b in $choiceBtns) { $b.Cursor = [System.Windows.Input.Cursors]::Arrow }
            $choiceBtns[$correct].Background  = $bc.ConvertFromString("#065F46")
            $choiceBtns[$correct].BorderBrush = $bc.ConvertFromString("#10B981")

            if ($picked -eq $correct) {
                $qState.score++
                Update-QuizWordResult -WordId $curWord.id -Correct $true | Out-Null
                $feedbackTxt.Text       = "ถูกต้อง!"
                $feedbackTxt.Foreground = $bc.ConvertFromString("#6EE7B7")
            } else {
                $qState.wrongCount++
                $choiceBtns[$picked].Background  = $bc.ConvertFromString("#7F1D1D")
                $choiceBtns[$picked].BorderBrush = $bc.ConvertFromString("#EF4444")
                $qState.missed += $curWord
                Update-QuizWordResult -WordId $curWord.id -Correct $false | Out-Null
                $feedbackTxt.Text       = "ยังไม่ถูก — คำนี้จะถูกเก็บไว้ทบทวน"
                $feedbackTxt.Foreground = $bc.ConvertFromString("#FCA5A5")
            }
            $scoreText.Text     = "ถูก: $($qState.score)  |  ผิด: $($qState.wrongCount)"
            $actionBtn.Content  = if ($qState.index -eq ($qState.questions.Count - 1)) { "ดูผลคะแนน" } else { "ข้อถัดไป ▶" }
            $actionBtn.Background = $bc.ConvertFromString("#0284C7")
            $actionBtn.Foreground = $bc.ConvertFromString("#FFFFFF")
        } else {
            $qState.index++
            if ($qState.index -ge $qState.questions.Count) {
                & $showResults
            } else {
                & $loadQuestion
            }
        }
    })

    $speakBtn.Add_Click({
        try {
            $q = $qState.questions[$qState.index]
            $Speech.SpeakAsyncCancelAll()
            $Speech.SpeakAsync($q.word) | Out-Null
        } catch {}
    })

    $retestMissedBtn.Add_Click({
        $missedCopy = @($qState.missed)
        $qState.questions  = @($missedCopy | Get-Random -Count $missedCopy.Count)
        $qState.index      = 0
        $qState.score      = 0
        $qState.wrongCount = 0
        $qState.missed     = @()
        $resultPanel.Visibility   = [System.Windows.Visibility]::Collapsed
        $questionPanel.Visibility = [System.Windows.Visibility]::Visible
        & $loadQuestion
    })

    $newBatchBtn.Add_Click({
        Start-NewDailyBatch | Out-Null
        $qWin.Close()
        Show-VocabPopup -OnlyIfUnread $false
    })

    $retryBtn.Add_Click({
        $qState.questions  = @($QuizWords | Get-Random -Count $QuizWords.Count)
        $qState.index      = 0
        $qState.score      = 0
        $qState.wrongCount = 0
        $qState.missed     = @()
        $resultPanel.Visibility   = [System.Windows.Visibility]::Collapsed
        $questionPanel.Visibility = [System.Windows.Visibility]::Visible
        & $loadQuestion
    })

    $closeQuiz = { $qWin.Close() }
    $doneBtn.Add_Click($closeQuiz)
    $closeTopBtn.Add_Click($closeQuiz)
    $qWin.Add_MouseLeftButtonDown({
        if ($_.LeftButton -eq [System.Windows.Input.MouseButtonState]::Pressed) {
            $qWin.DragMove()
        }
    })

    & $loadQuestion
    $qWin.ShowDialog() | Out-Null
}

function Show-VocabPopup {
    param([bool]$OnlyIfUnread = $true)

    $state = Get-ActiveState
    if ($OnlyIfUnread -and $state.is_read) {
        return
    }

    if ($null -ne $script:SettingsWindow) {
        try {
            $script:SettingsWindow.Activate() | Out-Null
            return
        } catch {
            $script:SettingsWindow = $null
        }
    }

    if ($null -ne $script:ActiveWindow) {
        try {
            $script:ActiveWindow.Activate() | Out-Null
            return
        } catch {
            $script:ActiveWindow = $null
        }
    }

    $wordObj = $VocabById[[int]$state.current_word_id]
    if ($null -eq $wordObj) { return }

    $settings = Get-Settings
    $Speech.Rate = $settings.speech_rate

    # Scale sizes based on font_scale setting (Large is default)
    $scale = switch ($settings.font_scale) {
        "Normal"     { 0.85 }
        "ExtraLarge" { 1.2 }
        default      { 1.0 }
    }

    $winWidth         = [Math]::Round(620 * $scale)
    $winHeight        = [Math]::Round(610 * $scale)
    $meaningBoxHeight = [Math]::Round(115 * $scale)
    $wordFontSize     = [Math]::Round(42 * $scale)
    $phonFontSize   = [Math]::Round(18 * $scale)
    $posFontSize    = [Math]::Round(16 * $scale)
    $labelFontSize  = [Math]::Round(13 * $scale)
    $meanFontSize   = [Math]::Round(22 * $scale)
    $exEnFontSize   = [Math]::Round(18 * $scale)
    $exThFontSize   = [Math]::Round(16 * $scale)
    $ctrlFontSize   = [Math]::Round(16 * $scale)

    $topmostStr = if ($settings.topmost) { "True" } else { "False" }

    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Daily Vocab"
        Width="$winWidth"
        Height="$winHeight"
        WindowStyle="None"
        AllowsTransparency="True"
        Background="Transparent"
        Topmost="$topmostStr"
        ShowInTaskbar="True">
    <Window.Resources>
        <Style TargetType="Button">
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Button">
                        <Border x:Name="BtnBorder"
                                Background="{TemplateBinding Background}"
                                BorderBrush="{TemplateBinding BorderBrush}"
                                BorderThickness="{TemplateBinding BorderThickness}"
                                CornerRadius="8"
                                Padding="{TemplateBinding Padding}">
                            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="BtnBorder" Property="Opacity" Value="0.88"/>
                            </Trigger>
                            <Trigger Property="IsPressed" Value="True">
                                <Setter TargetName="BtnBorder" Property="Opacity" Value="0.72"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
        <Style TargetType="ScrollBar">
            <Setter Property="Width" Value="8"/>
            <Setter Property="MinWidth" Value="8"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="ScrollBar">
                        <Border Background="#0F172A" CornerRadius="4" Margin="4,0,0,0">
                            <Track x:Name="PART_Track" IsDirectionReversed="True">
                                <Track.Thumb>
                                    <Thumb>
                                        <Thumb.Template>
                                            <ControlTemplate TargetType="Thumb">
                                                <Border x:Name="ThumbBorder" Background="#475569" CornerRadius="4"/>
                                                <ControlTemplate.Triggers>
                                                    <Trigger Property="IsMouseOver" Value="True">
                                                        <Setter TargetName="ThumbBorder" Property="Background" Value="#64748B"/>
                                                    </Trigger>
                                                </ControlTemplate.Triggers>
                                            </ControlTemplate>
                                        </Thumb.Template>
                                    </Thumb>
                                </Track.Thumb>
                            </Track>
                        </Border>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
    </Window.Resources>
    <Border Background="#1E293B"
            BorderBrush="#334155"
            BorderThickness="1.5"
            CornerRadius="16"
            Padding="28"
            Margin="14">
        <Border.Effect>
            <DropShadowEffect Color="#000000" BlurRadius="22" ShadowDepth="5" Opacity="0.5"/>
        </Border.Effect>
        <Grid>
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="*"/>
            </Grid.RowDefinitions>

            <!-- Top Bar -->
            <Grid Grid.Row="0" Margin="0,0,0,14">
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="*"/>
                    <ColumnDefinition Width="Auto"/>
                    <ColumnDefinition Width="Auto"/>
                </Grid.ColumnDefinitions>
                <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                    <Border Background="#0F172A" CornerRadius="8" Padding="10,5">
                        <TextBlock Text="DAILY VOCAB" Foreground="#38BDF8" FontSize="12" FontWeight="Bold" FontFamily="Segoe UI"/>
                    </Border>
                    <Border x:Name="StatusBadge" Background="#78350F" CornerRadius="8" Padding="10,5" Margin="10,0,0,0">
                        <TextBlock x:Name="StatusText" Text="ยังไม่อ่าน" Foreground="#FDE68A" FontSize="12" FontWeight="SemiBold" FontFamily="Segoe UI"/>
                    </Border>
                    <TextBlock x:Name="IndexText" Text="1 / 10" Foreground="#94A3B8" FontSize="13" FontWeight="SemiBold" FontFamily="Segoe UI" VerticalAlignment="Center" Margin="12,0,0,0"/>
                </StackPanel>
                <Button x:Name="SettingsBtn" Grid.Column="1" Padding="12,6" Margin="0,0,8,0"
                        Background="#334155" Foreground="#E2E8F0" BorderThickness="0"
                        FontSize="13" FontWeight="SemiBold" FontFamily="Segoe UI" Cursor="Hand">
                    <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                        <Viewbox Width="15" Height="15" Margin="0,0,6,0">
                            <Canvas Width="24" Height="24">
                                <Path Fill="#E2E8F0" Data="M19.14,12.94C19.18,12.64 19.2,12.33 19.2,12C19.2,11.68 19.18,11.36 19.13,11.06L21.16,9.48C21.34,9.34 21.39,9.07 21.28,8.87L19.36,5.55C19.24,5.33 18.99,5.26 18.77,5.33L16.38,6.29C15.88,5.91 15.35,5.59 14.76,5.35L14.4,2.81C14.36,2.57 14.16,2.4 13.92,2.4H10.08C9.84,2.4 9.65,2.57 9.61,2.81L9.25,5.35C8.66,5.59 8.12,5.92 7.63,6.29L5.24,5.33C5.02,5.25 4.77,5.33 4.65,5.55L2.74,8.87C2.62,9.08 2.66,9.34 2.86,9.48L4.89,11.06C4.84,11.36 4.8,11.69 4.8,12C4.8,12.31 4.82,12.64 4.87,12.94L2.84,14.52C2.66,14.66 2.61,14.93 2.72,15.13L4.64,18.45C4.76,18.67 5.01,18.74 5.23,18.67L7.62,17.71C8.12,18.09 8.65,18.41 9.24,18.65L9.6,21.19C9.65,21.43 9.84,21.6 10.08,21.6H13.92C14.16,21.6 14.36,21.43 14.39,21.19L14.75,18.65C15.34,18.41 15.88,18.09 16.37,17.71L18.76,18.67C18.98,18.75 19.23,18.67 19.35,18.45L21.27,15.13C21.39,14.91 21.34,14.66 21.15,14.52L19.14,12.94M12,15.6C10.02,15.6 8.4,13.98 8.4,12C8.4,10.02 10.02,8.4 12,8.4C13.98,8.4 15.6,10.02 15.6,12C15.6,13.98 13.98,15.6 12,15.6Z"/>
                            </Canvas>
                        </Viewbox>
                        <TextBlock Text="ตั้งค่า" VerticalAlignment="Center"/>
                    </StackPanel>
                </Button>
                <Button x:Name="TopCloseBtn" Grid.Column="2" Content="✕" Width="32" Height="32"
                        Background="#0F172A" Foreground="#94A3B8" BorderThickness="0"
                        FontSize="14" FontWeight="Bold" Cursor="Hand"/>
            </Grid>

            <!-- Segmented Navigation Tabs -->
            <Border Grid.Row="1" Background="#0F172A" CornerRadius="10" Padding="4" Margin="0,0,0,16">
                <Grid>
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="4"/>
                        <ColumnDefinition Width="*"/>
                    </Grid.ColumnDefinitions>
                    <Button x:Name="TabVocabBtn" Grid.Column="0" Padding="10,8"
                            Background="#0284C7" Foreground="#FFFFFF" BorderThickness="0"
                            FontSize="14" FontWeight="Bold" FontFamily="Segoe UI" Cursor="Hand">
                        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                            <Viewbox Width="15" Height="15" Margin="0,0,7,0">
                                <Canvas Width="24" Height="24">
                                    <Path Fill="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}" Data="M19,2L14,6.5V17.5L19,13V2M6.5,5C4.55,5 2.45,5.4 1,6.5V21.16C1,21.41 1.25,21.66 1.5,21.66C1.6,21.66 1.65,21.59 1.75,21.59C3.1,20.94 5.05,20.5 6.5,20.5C8.45,20.5 10.55,20.9 12,22C13.35,21.15 15.8,20.5 17.5,20.5C19.15,20.5 20.85,20.81 22.25,21.56C22.35,21.61 22.4,21.59 22.5,21.59C22.75,21.59 23,21.34 23,21.09V6.5C22.4,6.05 21.75,5.75 21,5.5V19C19.9,18.65 18.7,18.5 17.5,18.5C15.8,18.5 13.35,19.15 12,20V6.5C10.55,5.4 8.45,5 6.5,5Z"/>
                                </Canvas>
                            </Viewbox>
                            <TextBlock Text="คำศัพท์" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                    <Button x:Name="TabSummaryBtn" Grid.Column="2" Padding="10,8"
                            Background="#0F172A" Foreground="#94A3B8" BorderThickness="0"
                            FontSize="14" FontWeight="SemiBold" FontFamily="Segoe UI" Cursor="Hand">
                        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                            <Viewbox Width="15" Height="15" Margin="0,0,7,0">
                                <Canvas Width="24" Height="24">
                                    <Path Fill="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}" Data="M19,3H14.82C14.4,1.84 13.3,1 12,1C10.7,1 9.6,1.84 9.18,3H5A2,2 0 0,0 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V5A2,2 0 0,0 19,3M12,3A1,1 0 0,1 13,4A1,1 0 0,1 12,5A1,1 0 0,1 11,4A1,1 0 0,1 12,3M10,17L6,13L7.41,11.59L10,14.17L16.59,7.58L18,9L10,17Z"/>
                                </Canvas>
                            </Viewbox>
                            <TextBlock x:Name="TabSummaryText" Text="สรุปวันนี้ (0)" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                </Grid>
            </Border>

            <!-- Tab 1: Word Card -->
            <Grid x:Name="VocabPanel" Grid.Row="2" Visibility="Visible">
                <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="$meaningBoxHeight"/>
                    <RowDefinition Height="*"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                </Grid.RowDefinitions>

                <!-- Word & Phonetic -->
                <StackPanel Grid.Row="0">
                    <TextBlock x:Name="WordText" Text="word" Foreground="#F8FAFC" FontSize="$wordFontSize" FontWeight="Bold" FontFamily="Segoe UI" TextWrapping="Wrap"/>
                    <StackPanel Orientation="Horizontal" Margin="0,6,0,14">
                        <TextBlock x:Name="ReadingThText" Text="คำอ่าน" Foreground="#FDE68A" FontSize="$phonFontSize" FontWeight="SemiBold" FontFamily="Segoe UI" Padding="0,3,0,4" VerticalAlignment="Center"/>
                        <TextBlock x:Name="PhoneticText" Text="  (/phonetic/)" Foreground="#94A3B8" FontSize="$posFontSize" FontFamily="Segoe UI" VerticalAlignment="Center"/>
                        <TextBlock Text="  •  " Foreground="#475569" FontSize="$phonFontSize" VerticalAlignment="Center"/>
                        <TextBlock x:Name="PosText" Text="pos" Foreground="#38BDF8" FontSize="$posFontSize" FontStyle="Italic" FontFamily="Segoe UI" VerticalAlignment="Center"/>
                    </StackPanel>
                </StackPanel>

                <!-- Meaning (fixed height + scroll) -->
                <Border Grid.Row="1" Background="#0F172A" CornerRadius="12" Padding="18,12" Margin="0,0,0,12">
                    <Grid>
                        <Grid.RowDefinitions>
                            <RowDefinition Height="Auto"/>
                            <RowDefinition Height="*"/>
                        </Grid.RowDefinitions>
                        <TextBlock Grid.Row="0" Text="ความหมาย" Foreground="#64748B" FontSize="$labelFontSize" FontWeight="SemiBold" FontFamily="Segoe UI" Margin="0,0,0,4"/>
                        <ScrollViewer Grid.Row="1" VerticalScrollBarVisibility="Auto">
                            <TextBlock x:Name="MeaningText" Text="meaning" Foreground="#F1F5F9" FontSize="$meanFontSize" FontWeight="SemiBold" FontFamily="Segoe UI" TextWrapping="Wrap"/>
                        </ScrollViewer>
                    </Grid>
                </Border>

                <!-- Example (fills remaining space + scroll) -->
                <Border Grid.Row="2" Background="#0F172A" CornerRadius="12" Padding="18,12" Margin="0,0,0,16">
                    <Grid>
                        <Grid.RowDefinitions>
                            <RowDefinition Height="Auto"/>
                            <RowDefinition Height="*"/>
                        </Grid.RowDefinitions>
                        <TextBlock Grid.Row="0" Text="ตัวอย่างประโยค" Foreground="#64748B" FontSize="$labelFontSize" FontWeight="SemiBold" FontFamily="Segoe UI" Margin="0,0,0,4"/>
                        <ScrollViewer Grid.Row="1" VerticalScrollBarVisibility="Auto">
                            <StackPanel>
                                <TextBlock x:Name="ExampleEnText" Text="example" Foreground="#E2E8F0" FontSize="$exEnFontSize" FontFamily="Segoe UI" TextWrapping="Wrap"/>
                                <TextBlock x:Name="ExampleThText" Text="example th" Foreground="#94A3B8" FontSize="$exThFontSize" FontFamily="Segoe UI" TextWrapping="Wrap" Margin="0,6,0,0"/>
                            </StackPanel>
                        </ScrollViewer>
                    </Grid>
                </Border>

                <!-- Bottom Actions Row 1: Read & Speak -->
                <Grid Grid.Row="3" Margin="0,0,0,12">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    <CheckBox x:Name="ReadCheckBox" VerticalAlignment="Center" Cursor="Hand" Foreground="#F8FAFC" FontSize="$ctrlFontSize" FontFamily="Segoe UI" FontWeight="SemiBold">
                        <TextBlock Text="อ่านแล้ว (Mark as Read)" Foreground="#F8FAFC" FontSize="$ctrlFontSize" Margin="6,0,0,0"/>
                    </CheckBox>
                    <Button x:Name="SpeakBtn" Grid.Column="1" Padding="16,9"
                            Background="#334155" Foreground="#F8FAFC" BorderThickness="0"
                            FontSize="$ctrlFontSize" FontFamily="Segoe UI" FontWeight="SemiBold" Cursor="Hand">
                        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                            <Viewbox Width="18" Height="18" Margin="0,0,8,0">
                                <Canvas Width="24" Height="24">
                                    <Path Fill="#F8FAFC" Data="M3,9V15H7L12,20V4L7,9H3M16.5,12C16.5,10.23 15.48,8.71 14,7.97V16.02C15.48,15.29 16.5,13.77 16.5,12M14,3.23V5.29C16.89,6.15 19,8.83 19,12C19,15.17 16.89,17.85 14,18.71V20.77C18.01,19.86 21,16.28 21,12C21,7.72 18.01,4.14 14,3.23Z"/>
                                </Canvas>
                            </Viewbox>
                            <TextBlock Text="ฟังเสียง" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                </Grid>

                <!-- Bottom Actions Row 2: Prev / Next / Close -->
                <Grid Grid.Row="4">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="Auto"/>
                        <ColumnDefinition Width="Auto"/>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    <Button x:Name="PrevBtn" Grid.Column="0" Content="◀ ก่อนหน้า" Padding="14,9" Margin="0,0,8,0"
                            Background="#334155" Foreground="#E2E8F0" BorderThickness="0"
                            FontSize="$ctrlFontSize" FontFamily="Segoe UI" FontWeight="SemiBold" Cursor="Hand"/>
                    <Button x:Name="NextBtn" Grid.Column="1" Content="ถัดไป ▶" Padding="14,9"
                            Background="#334155" Foreground="#E2E8F0" BorderThickness="0"
                            FontSize="$ctrlFontSize" FontFamily="Segoe UI" FontWeight="SemiBold" Cursor="Hand"/>
                    <Button x:Name="CloseBtn" Grid.Column="3" Content="ปิด" Padding="24,9"
                            Background="#0284C7" Foreground="#FFFFFF" BorderThickness="0"
                            FontSize="$ctrlFontSize" FontFamily="Segoe UI" FontWeight="Bold" Cursor="Hand"/>
                </Grid>
            </Grid>

            <!-- Tab 2: Today's Summary -->
            <Grid x:Name="SummaryPanel" Grid.Row="2" Visibility="Collapsed">
                <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="*"/>
                    <RowDefinition Height="Auto"/>
                </Grid.RowDefinitions>
                <TextBlock x:Name="SummaryHeaderText" Grid.Row="0" Text="คำศัพท์ที่อ่านแล้ววันนี้ (0 คำ)" Foreground="#F8FAFC" FontSize="$meanFontSize" FontWeight="Bold" FontFamily="Segoe UI" Margin="0,0,0,8"/>
                <Border x:Name="QuizStatusBanner" Grid.Row="1" Background="#0F172A" CornerRadius="10" Padding="12,8" Margin="0,0,0,12">
                    <TextBlock x:Name="QuizStatusText" Text="สถานะ: ยังอ่านไม่ครบเป้าหมาย" Foreground="#FDE68A" FontSize="13" FontWeight="SemiBold" FontFamily="Segoe UI" TextWrapping="Wrap"/>
                </Border>
                <ScrollViewer Grid.Row="2" VerticalScrollBarVisibility="Auto" Margin="0,0,0,16">
                    <StackPanel x:Name="SummaryListPanel"/>
                </ScrollViewer>
                <Grid Grid.Row="3">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="Auto"/>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="Auto"/>
                        <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    <Button x:Name="NewBatchBtn" Grid.Column="0" Padding="16,9"
                            Background="#334155" Foreground="#94A3B8" BorderThickness="0"
                            FontSize="$ctrlFontSize" FontFamily="Segoe UI" FontWeight="Bold" Cursor="Hand">
                        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                            <Viewbox Width="16" Height="16" Margin="0,0,7,0">
                                <Canvas Width="24" Height="24">
                                    <Path Fill="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}" Data="M4,18L12.5,12L4,6V18M13,6V18L21.5,12L13,6Z"/>
                                </Canvas>
                            </Viewbox>
                            <TextBlock Text="เริ่มชุดใหม่" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                    <Button x:Name="StartQuizBtn" Grid.Column="2" Padding="16,9" Margin="0,0,10,0"
                            Background="#334155" Foreground="#F8FAFC" BorderThickness="0"
                            FontSize="$ctrlFontSize" FontFamily="Segoe UI" FontWeight="SemiBold" Cursor="Hand">
                        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                            <Viewbox Width="16" Height="16" Margin="0,0,7,0">
                                <Canvas Width="24" Height="24">
                                    <Path Fill="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}" Data="M14,2H6A2,2 0 0,0 4,4V20A2,2 0 0,0 6,22H18A2,2 0 0,0 20,20V8L14,2M18,20H6V4H13V9H18V20M10.95,18L7.4,14.45L8.81,13.04L10.94,15.16L15.18,10.92L16.59,12.34L10.95,18Z"/>
                                </Canvas>
                            </Viewbox>
                            <TextBlock Text="ทำแบบทดสอบ" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                    <Button x:Name="SummaryCloseBtn" Grid.Column="3" Content="ปิด" Padding="24,9"
                            Background="#0284C7" Foreground="#FFFFFF" BorderThickness="0"
                            FontSize="$ctrlFontSize" FontFamily="Segoe UI" FontWeight="Bold" Cursor="Hand"/>
                </Grid>
            </Grid>
        </Grid>
    </Border>
</Window>
"@

    $reader = New-Object System.Xml.XmlNodeReader $xaml
    $window = [Windows.Markup.XamlReader]::Load($reader)

    $wordText          = $window.FindName("WordText")
    $readingThText     = $window.FindName("ReadingThText")
    $phoneticText      = $window.FindName("PhoneticText")
    $posText           = $window.FindName("PosText")
    $meaningText       = $window.FindName("MeaningText")
    $exampleEnText     = $window.FindName("ExampleEnText")
    $exampleThText     = $window.FindName("ExampleThText")
    $readCheckBox      = $window.FindName("ReadCheckBox")
    $statusBadge       = $window.FindName("StatusBadge")
    $statusText        = $window.FindName("StatusText")
    $indexText         = $window.FindName("IndexText")
    $speakBtn          = $window.FindName("SpeakBtn")
    $prevBtn           = $window.FindName("PrevBtn")
    $nextBtn           = $window.FindName("NextBtn")
    $settingsBtn       = $window.FindName("SettingsBtn")
    $closeBtn          = $window.FindName("CloseBtn")
    $topCloseBtn       = $window.FindName("TopCloseBtn")
    $tabVocabBtn       = $window.FindName("TabVocabBtn")
    $tabSummaryBtn     = $window.FindName("TabSummaryBtn")
    $tabSummaryText    = $window.FindName("TabSummaryText")
    $vocabPanel        = $window.FindName("VocabPanel")
    $summaryPanel      = $window.FindName("SummaryPanel")
    $summaryHeaderText = $window.FindName("SummaryHeaderText")
    $quizStatusBanner  = $window.FindName("QuizStatusBanner")
    $quizStatusText    = $window.FindName("QuizStatusText")
    $summaryListPanel  = $window.FindName("SummaryListPanel")
    $newBatchBtn       = $window.FindName("NewBatchBtn")
    $startQuizBtn      = $window.FindName("StartQuizBtn")
    $summaryCloseBtn   = $window.FindName("SummaryCloseBtn")

    $brushConverter = New-Object System.Windows.Media.BrushConverter
    $todayWords = @()
    foreach ($wid in @($state.today_word_ids)) {
        $found = $VocabById[[int]$wid]
        if ($null -ne $found) { $todayWords += $found }
    }
    if ($todayWords.Count -eq 0) { $todayWords = @($VocabList[0]) }

    $script:CurrentIndex = 0
    $todayReadSet = @($state.today_read_ids)
    for ($i = 0; $i -lt $todayWords.Count; $i++) {
        if ($todayReadSet -notcontains $todayWords[$i].id) {
            $script:CurrentIndex = $i
            break
        }
    }
    $script:IsUpdatingUI = $false

    $updateBadge = {
        param([bool]$isRead)
        if ($isRead) {
            $statusBadge.Background = $brushConverter.ConvertFromString("#064E3B")
            $statusText.Foreground  = $brushConverter.ConvertFromString("#6EE7B7")
            $statusText.Text        = "อ่านแล้ว ✓"
        } else {
            $statusBadge.Background = $brushConverter.ConvertFromString("#78350F")
            $statusText.Foreground  = $brushConverter.ConvertFromString("#FDE68A")
            $statusText.Text        = "ยังไม่อ่าน"
        }
    }

    $updateSummaryTabTitle = {
        $st = Get-ActiveState
        $curSettings = Get-Settings
        $cnt = @($st.today_read_ids).Count
        $tabSummaryText.Text = "สรุปวันนี้ ($cnt / $($curSettings.words_per_day))"
    }

    $setHighlightedText = {
        param(
            $TextBlock,
            [string]$FullText,
            [string[]]$Targets,
            [string]$HighlightHex,
            [bool]$WordBoundary
        )
        $TextBlock.Inlines.Clear()
        if ([string]::IsNullOrEmpty($FullText)) { return }

        $validTargets = @($Targets | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Sort-Object Length -Descending)
        if ($validTargets.Count -eq 0) {
            $TextBlock.Inlines.Add((New-Object System.Windows.Documents.Run($FullText))) | Out-Null
            return
        }

        $escaped = @($validTargets | ForEach-Object { [regex]::Escape($_.Trim()) })
        $pattern = if ($WordBoundary) { "(?i)\b(?:" + ($escaped -join "|") + ")(?:s|es|ed|ing)?\b" } else { "(?:" + ($escaped -join "|") + ")" }
        $matches = [regex]::Matches($FullText, $pattern)
        if ($matches.Count -eq 0) {
            $TextBlock.Inlines.Add((New-Object System.Windows.Documents.Run($FullText))) | Out-Null
            return
        }

        $hlBrush = $brushConverter.ConvertFromString($HighlightHex)
        $pos = 0
        foreach ($m in $matches) {
            if ($m.Index -gt $pos) {
                $TextBlock.Inlines.Add((New-Object System.Windows.Documents.Run($FullText.Substring($pos, $m.Index - $pos)))) | Out-Null
            }
            $hlRun = New-Object System.Windows.Documents.Run($m.Value)
            $hlRun.Foreground = $hlBrush
            $hlRun.FontWeight = [System.Windows.FontWeights]::Bold
            $hlRun.TextDecorations = [System.Windows.TextDecorations]::Underline
            $TextBlock.Inlines.Add($hlRun) | Out-Null
            $pos = $m.Index + $m.Length
        }
        if ($pos -lt $FullText.Length) {
            $TextBlock.Inlines.Add((New-Object System.Windows.Documents.Run($FullText.Substring($pos)))) | Out-Null
        }
    }

    $renderCurrentWord = {
        $w = $todayWords[$script:CurrentIndex]
        $st = Get-ActiveState
        $todayReadIds = @($st.today_read_ids)
        $isWordRead = ($todayReadIds -contains $w.id)

        $script:IsUpdatingUI = $true
        Resolve-ExampleThai -WordObj $w
        $wordText.Text      = $w.word
        $readingThText.Text = if ($w.reading_th) { $w.reading_th } else { "" }
        $phoneticText.Text  = if ($w.phonetic) { "  ($($w.phonetic))" } else { "" }
        $posText.Text       = $w.pos
        $meaningText.Text   = $w.meaning_th

        & $setHighlightedText $exampleEnText $w.example @($w.word) "#38BDF8" $true
        $exampleThText.Text = $w.example_th

        $indexText.Text     = "$($script:CurrentIndex + 1) / $($todayWords.Count)"
        $readCheckBox.IsChecked = $isWordRead
        & $updateBadge $isWordRead
        & $updateSummaryTabTitle
        $script:IsUpdatingUI = $false
    }

    $switchTab = {
        param([string]$TabName)
        if ($TabName -eq "Summary") {
            $vocabPanel.Visibility   = [System.Windows.Visibility]::Collapsed
            $summaryPanel.Visibility = [System.Windows.Visibility]::Visible
            $tabVocabBtn.Background  = $brushConverter.ConvertFromString("#0F172A")
            $tabVocabBtn.Foreground  = $brushConverter.ConvertFromString("#94A3B8")
            $tabSummaryBtn.Background = $brushConverter.ConvertFromString("#0284C7")
            $tabSummaryBtn.Foreground = $brushConverter.ConvertFromString("#FFFFFF")

            # Populate summary list
            $summaryListPanel.Children.Clear()
            $st = Get-ActiveState
            $curSettings = Get-Settings
            $todayIds = @($st.today_read_ids)
            $passedIds = @($st.quiz_passed_ids)
            $reviewIds = @($st.review_queue_ids)
            $totalBatch = @($st.today_word_ids).Count
            $summaryHeaderText.Text = "คำศัพท์ที่อ่านแล้ววันนี้ ($($todayIds.Count) / $totalBatch คำ)"

            $batchDone = Test-BatchCompleted -StateObj $st
            if ($batchDone) {
                $quizStatusBanner.Background = $brushConverter.ConvertFromString("#064E3B")
                $quizStatusText.Foreground   = $brushConverter.ConvertFromString("#6EE7B7")
                $quizStatusText.Text         = "อ่านครบ $totalBatch/$totalBatch และสอบผ่านครบทุกคำแล้ว — กด 'เริ่มชุดใหม่' ได้เลย"
                $newBatchBtn.Background      = $brushConverter.ConvertFromString("#059669")
                $newBatchBtn.Foreground      = $brushConverter.ConvertFromString("#FFFFFF")
            } else {
                $quizStatusBanner.Background = $brushConverter.ConvertFromString("#0F172A")
                $quizStatusText.Foreground   = $brushConverter.ConvertFromString("#FDE68A")
                $passedToday = @($st.today_word_ids | Where-Object { $passedIds -contains $_ }).Count
                $quizStatusText.Text         = "อ่านแล้ว $($todayIds.Count)/$totalBatch คำ  •  สอบผ่าน $passedToday/$totalBatch คำ"
                $newBatchBtn.Background      = $brushConverter.ConvertFromString("#334155")
                $newBatchBtn.Foreground      = $brushConverter.ConvertFromString("#94A3B8")
            }

            if ($todayIds.Count -eq 0) {
                $emptyTxt = New-Object System.Windows.Controls.TextBlock
                $emptyTxt.Text = "ยังไม่ได้กดอ่านคำศัพท์ในวันนี้เลยครับ"
                $emptyTxt.Foreground = $brushConverter.ConvertFromString("#64748B")
                $emptyTxt.FontSize = $exEnFontSize
                $emptyTxt.FontFamily = New-Object System.Windows.Media.FontFamily("Segoe UI")
                $emptyTxt.Margin = New-Object System.Windows.Thickness(0, 12, 0, 12)
                $summaryListPanel.Children.Add($emptyTxt) | Out-Null
            } else {
                foreach ($rid in $todayIds) {
                    $rw = $VocabById[[int]$rid]
                    if ($null -eq $rw) { continue }

                    $card = New-Object System.Windows.Controls.Border
                    $card.Background = $brushConverter.ConvertFromString("#0F172A")
                    $card.BorderBrush = $brushConverter.ConvertFromString("#1E293B")
                    $card.BorderThickness = New-Object System.Windows.Thickness(1)
                    $card.CornerRadius = New-Object System.Windows.CornerRadius(10)
                    $card.Padding = New-Object System.Windows.Thickness(14, 10, 14, 10)
                    $card.Margin = New-Object System.Windows.Thickness(0, 0, 0, 8)
                    $card.Cursor = [System.Windows.Input.Cursors]::Hand
                    $card.Tag = $rw.id

                    $card.Add_MouseEnter({
                        param($s, $e)
                        $s.Background  = $brushConverter.ConvertFromString("#273549")
                        $s.BorderBrush = $brushConverter.ConvertFromString("#38BDF8")
                    })
                    $card.Add_MouseLeave({
                        param($s, $e)
                        $s.Background  = $brushConverter.ConvertFromString("#0F172A")
                        $s.BorderBrush = $brushConverter.ConvertFromString("#1E293B")
                    })

                    $sp = New-Object System.Windows.Controls.StackPanel
                    $row1 = New-Object System.Windows.Controls.TextBlock
                    $row1.Text = "$($rw.word)  ($($rw.reading_th))"
                    $row1.Foreground = $brushConverter.ConvertFromString("#F8FAFC")
                    $row1.FontSize = $exEnFontSize
                    $row1.FontWeight = [System.Windows.FontWeights]::Bold
                    $row1.FontFamily = New-Object System.Windows.Media.FontFamily("Segoe UI")

                    $row2 = New-Object System.Windows.Controls.TextBlock
                    $row2.Text = $rw.meaning_th
                    $row2.Foreground = $brushConverter.ConvertFromString("#94A3B8")
                    $row2.FontSize = $exThFontSize
                    $row2.FontFamily = New-Object System.Windows.Media.FontFamily("Segoe UI")
                    $row2.TextWrapping = [System.Windows.TextWrapping]::Wrap

                    $sp.Children.Add($row1) | Out-Null
                    $sp.Children.Add($row2) | Out-Null
                    $card.Child = $sp

                    $card.Add_MouseLeftButtonUp({
                        param($s, $e)
                        $targetId = [int]$s.Tag
                        for ($idx = 0; $idx -lt $todayWords.Count; $idx++) {
                            if ($todayWords[$idx].id -eq $targetId) {
                                $script:CurrentIndex = $idx
                                break
                            }
                        }
                        & $renderCurrentWord
                        & $switchTab "Vocab"
                        $e.Handled = $true
                    })

                    $summaryListPanel.Children.Add($card) | Out-Null
                }
            }
        } else {
            $summaryPanel.Visibility = [System.Windows.Visibility]::Collapsed
            $vocabPanel.Visibility   = [System.Windows.Visibility]::Visible
            $tabVocabBtn.Background  = $brushConverter.ConvertFromString("#0284C7")
            $tabVocabBtn.Foreground  = $brushConverter.ConvertFromString("#FFFFFF")
            $tabSummaryBtn.Background = $brushConverter.ConvertFromString("#0F172A")
            $tabSummaryBtn.Foreground = $brushConverter.ConvertFromString("#94A3B8")
        }
    }

    & $renderCurrentWord

    $tabVocabBtn.Add_Click({ & $switchTab "Vocab" })
    $tabSummaryBtn.Add_Click({ & $switchTab "Summary" })

    $readCheckBox.Add_Checked({
        if ($script:IsUpdatingUI) { return }
        $w = $todayWords[$script:CurrentIndex]
        Set-WordReadStatus -WordId $w.id -IsRead $true | Out-Null
        & $updateBadge $true
        & $updateSummaryTabTitle
    })

    $readCheckBox.Add_Unchecked({
        if ($script:IsUpdatingUI) { return }
        $w = $todayWords[$script:CurrentIndex]
        Set-WordReadStatus -WordId $w.id -IsRead $false | Out-Null
        & $updateBadge $false
        & $updateSummaryTabTitle
    })

    $prevBtn.Add_Click({
        $script:CurrentIndex = ($script:CurrentIndex - 1 + $todayWords.Count) % $todayWords.Count
        & $renderCurrentWord
    })

    $nextBtn.Add_Click({
        $script:CurrentIndex = ($script:CurrentIndex + 1) % $todayWords.Count
        & $renderCurrentWord
    })

    $speakBtn.Add_Click({
        try {
            $w = $todayWords[$script:CurrentIndex]
            $Speech.SpeakAsyncCancelAll()
            $Speech.SpeakAsync($w.word) | Out-Null
        } catch {}
    })

    $settingsBtn.Add_Click({
        Show-SettingsWindow
    })

    $launchTodayQuiz = {
        $st = Get-ActiveState
        $qWords = @()
        foreach ($rid in @($st.today_read_ids)) {
            $rw = $VocabById[[int]$rid]
            if ($null -ne $rw) { $qWords += $rw }
        }
        Show-QuizWindow -QuizWords $qWords
    }

    $newBatchBtn.Add_Click({
        $st = Get-ActiveState
        if (-not (Test-BatchCompleted -StateObj $st)) {
            [System.Windows.Forms.MessageBox]::Show(
                "ต้องอ่านคำศัพท์ให้ครบทุกคำในชุดนี้ และทำแบบทดสอบให้ผ่านครบทุกคำก่อน จึงจะเริ่มชุดใหม่ได้ครับ",
                "ยังไม่สามารถเริ่มชุดใหม่ได้",
                [System.Windows.Forms.MessageBoxButtons]::OK,
                [System.Windows.Forms.MessageBoxIcon]::Information
            ) | Out-Null
            return
        }
        Start-NewDailyBatch | Out-Null
        $window.Close()
        Show-VocabPopup -OnlyIfUnread $false
    })

    $startQuizBtn.Add_Click({
        & $launchTodayQuiz
        if ($vocabPanel.Visibility -eq [System.Windows.Visibility]::Collapsed) {
            & $switchTab "Summary"
        }
    })

    $closeAction = {
        $st = Get-ActiveState
        $today = (Get-Date).ToString("yyyy-MM-dd")
        $shouldQuiz = $st.is_read -and ($st.quiz_done_date -ne $today) -and (@($st.today_read_ids).Count -gt 0)
        $window.Close()
        if ($shouldQuiz) {
            $st.quiz_done_date = $today
            Save-State $st
            & $launchTodayQuiz
        }
    }
    $closeBtn.Add_Click($closeAction)
    $summaryCloseBtn.Add_Click($closeAction)
    $topCloseBtn.Add_Click($closeAction)

    $window.Add_Loaded({
        Apply-WindowPosition -Window $window -Position $settings.window_position
        if ($settings.auto_speak) {
            try {
                $Speech.SpeakAsyncCancelAll()
                $Speech.SpeakAsync($wordObj.word) | Out-Null
            } catch {}
        }
    })

    $window.Add_MouseLeftButtonDown({
        if ($_.LeftButton -eq [System.Windows.Input.MouseButtonState]::Pressed) {
            $window.DragMove()
        }
    })

    $window.Add_Closed({
        $script:ActiveWindow = $null
    })

    $script:ActiveWindow = $window
    $window.ShowDialog() | Out-Null
}

# Setup System Tray Icon
$notifyIcon = New-Object System.Windows.Forms.NotifyIcon
$notifyIcon.Icon = [System.Drawing.SystemIcons]::Information
$notifyIcon.Text = "Daily Vocab - ศัพท์ภาษาอังกฤษวันละคำ"
$notifyIcon.Visible = $true

$contextMenu = New-Object System.Windows.Forms.ContextMenuStrip
$showItem     = $contextMenu.Items.Add("แสดงคำศัพท์วันนี้ (Show Word)")
$settingsItem = $contextMenu.Items.Add("ตั้งค่า (Settings)")
$restartItem  = $contextMenu.Items.Add("รีสตาร์ทโปรแกรม (Restart)")
$exitItem     = $contextMenu.Items.Add("ออกจากโปรแกรม (Exit)")
$notifyIcon.ContextMenuStrip = $contextMenu

$showItem.Add_Click({
    Show-VocabPopup -OnlyIfUnread $false
})

$settingsItem.Add_Click({
    Show-SettingsWindow
})

$notifyIcon.Add_DoubleClick({
    Show-VocabPopup -OnlyIfUnread $false
})

# Setup interval timer from settings
$initialSettings = Get-Settings
$script:Timer = New-Object System.Windows.Forms.Timer
$script:Timer.Interval = [Math]::Max(1, $initialSettings.interval_minutes) * 60 * 1000
$script:Timer.Add_Tick({
    Show-VocabPopup -OnlyIfUnread $true
})

$restartItem.Add_Click({
    if ($null -ne $script:SettingsWindow) { try { $script:SettingsWindow.Close() } catch {} }
    if ($null -ne $script:ActiveWindow)   { try { $script:ActiveWindow.Close() } catch {} }
    $script:Timer.Stop()
    $script:Timer.Dispose()
    $notifyIcon.Visible = $false
    $notifyIcon.Dispose()
    $Speech.Dispose()
    try { $mutex.ReleaseMutex(); $mutex.Dispose() } catch {}
    Start-Process "wscript.exe" -ArgumentList "`"$TargetVbs`""
    [System.Windows.Forms.Application]::Exit()
})

$exitItem.Add_Click({
    $script:Timer.Stop()
    $script:Timer.Dispose()
    $notifyIcon.Visible = $false
    $notifyIcon.Dispose()
    $Speech.Dispose()
    [System.Windows.Forms.Application]::Exit()
})

# Show popup immediately on start if today's word is unread (or if -ForceShow)
$startTimer = New-Object System.Windows.Forms.Timer
$startTimer.Interval = 300
$startTimer.Add_Tick({
    $startTimer.Stop()
    $startTimer.Dispose()
    Show-VocabPopup -OnlyIfUnread (-not $ForceShow)
    $script:Timer.Start()
})
$startTimer.Start()

[System.Windows.Forms.Application]::Run()
try { $mutex.ReleaseMutex(); $mutex.Dispose() } catch {}
