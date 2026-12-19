Imports System.Numerics
Imports System.Text

Public Class NativeTrainer
    Inherits [Mod]

    Private ReadOnly _stack As New List(Of Menu)
    Private _open As Boolean
    Private _status As String = ""
    Private _root As Menu

    Private ReadOnly _repeatAt As New Dictionary(Of Integer, Long)
    Private ReadOnly _wasDown As New HashSet(Of Integer)

    ' Values the items change.
    Private _creditStep As Integer = 10000
    Private _xpStep As Integer = 1000
    Private _tombolaStep As Integer = 1
    Private _tombolaScale As Single = 1.0F
    Private _damageSide As eDamageSide
    Private _spawnIndex As Integer
    Private _spawnStyle As SpawnStyle = SpawnStyle.Parked
    Private ReadOnly _spawns As New List(Of SpawnedCar)
    Private _damageStrength As Single = 8
    Private _weatherIndex As Integer
    Private _stationIndex As Integer
    Private _soundIndex As Integer = 1
    Private _shot As Byte = 17
    Private _tilt As Single
    Private _holdGameHud As Boolean
    Private _godMode As Boolean = False
    Private _nextRepair As Long

    Private ReadOnly _iniPath As String = IO.Path.Combine(ModPlatform.ModsDir, "NativeTrainer.ini")
    Private _routes As Boolean
    ' Forza Horizon 2 Presents Fast & Furious (Platform.NET in fh2ff-mods): it has one map and a career of its own, so the
    ' SDK's travel between maps, places and routes are off there, and their entries aren't shown. Told by the mods
    ' folder's name rather than ModPlatform.IsFastAndFurious, so the trainer still runs on an SDK older than that.
    Private Shared ReadOnly _ff As Boolean = String.Equals(IO.Path.GetFileName(ModPlatform.ModsDir), "fh2ff-mods", StringComparison.OrdinalIgnoreCase)

    Public Overrides ReadOnly Property Info As ModInfo
        Get
            Return New ModInfo("NativeTrainer", "1.1.0") With {
                .Description = "A trainer menu: F4 opens it, the numpad moves round it (8 2 4 6, 5 selects, 0 goes back).",
                .CheckUpdates = True,
                .GithubRepo = "qiangqiang101/FH2-NativeTrainer",
                .OfflineOnly = True
            }
        End Get
    End Property

    Protected Overrides Sub OnInit()
        ' "Route to nearest" needs the navigation hook from the start, and FH2 ANNA turns its own routes off when another
        ' mod has it: so only when the ini asks (Teleport > Route to nearest: on, then restart).
        _routes = IO.File.Exists(_iniPath) AndAlso IO.File.ReadAllText(_iniPath).Contains("Routes=1")
        If _routes AndAlso Not _ff Then World.PrepareRoutes()
        ' Room for World > Spawn a car: 4 fewer traffic cars loaded.
        World.ReserveCarSlots(4)
        DeclareUi(UiUses.Popups Or UiUses.Tips)

        ' The HUD layer and its canvas: only from here, before the game writes its HUD page.
        Dim xaml = CanvasXaml()
        Dim layer = HudLayer.Add(HudParts.Canvas Or HudParts.Feed, 3000)
        Dim canvas = layer AndAlso HudLayer.AddCanvas(xaml, NumberCount, TextCount)
        ' After a hot reload the game keeps the canvas of the copy it started with: if this copy's layout differs, its
        ' numbers land on the wrong rows. So only draw on a canvas this copy made.
        _canvasMine = canvas
        Log($"HUD layer: offered {HudLayer.IsOffered} (version {HudLayer.Version}), layer {layer}, canvas {canvas}, {Bindings(xaml)} bindings")

        AddHotkey(New HotkeyOptions("Open", "Open / close the trainer", New HotkeyBinding(&H73UI, KeyModifiers.None, Nothing)) With {
            .Pressed = Sub() Toggle()
        })
        AddHandler Game.Tick, AddressOf OnTick
        AddHandler Camera.ViewUpdated, AddressOf Tilt
        AddHandler Race.Started, Sub() Say($"race started: {Race.Participants.Count} cars, route {Race.RouteId}")
        AddHandler Race.Finished, Sub(p) If p.IsPlayer Then Say($"you finished P{p.Place} in {p.Time:mm\:ss\.fff}")
        AddHandler Radio.Changed, Sub() Log($"radio: {Radio.Station}: {Radio.Song} by {Radio.Artist}")
        _root = BuildMenus()
        AddTestCommands()
        Log("ready: F4 opens the trainer")
    End Sub

    ' Commands for testing from outside the game: fh2mod NativeTrainer <command> [args].
    Private Sub AddTestCommands()
        AddCommand("status", "your car and where it is", Function(a) OnGame(Function()
                                                                                Dim c = Player.Car
                                                                                Return If(c Is Nothing, "no car", $"car {c.Model?.FullName} at {c.Position} speed {c.SpeedKmh:F0} km/h")
                                                                            End Function))
        AddCommand("spawn", "spawn [carId] [parked|traffic]: a car 10 m ahead (the car you're in if no id)", Function(a) OnGame(Function()
                                                                                                                                    Dim c = Car()
                                                                                                                                    Dim words = a.Split(" "c, StringSplitOptions.RemoveEmptyEntries)
                                                                                                                                    Dim id = If(words.Length > 0 AndAlso Integer.TryParse(words(0), Nothing), Integer.Parse(words(0)), c.ModelId)
                                                                                                                                    Dim style = If(words.Any(Function(w) w.Equals("traffic", StringComparison.OrdinalIgnoreCase)), SpawnStyle.Traffic, SpawnStyle.Parked)
                                                                                                                                    Dim fwd = c.ForwardFlat
                                                                                                                                    If fwd = Vector3.Zero Then fwd = Vector3.UnitZ
                                                                                                                                    _spawns.Add(World.SpawnCar(id, c.Position + fwd * (10 + 6 * World.SpawnedCars.Count) + Vector3.UnitY * 0.5F, If(style = SpawnStyle.Traffic, fwd, -fwd), style))
                                                                                                                                    Return $"asked for car {id} ({style}) ahead"
                                                                                                                                End Function))
        AddCommand("spawns", "the spawned cars and how they're doing", Function(a) OnGame(Function()
                                                                                              Dim lines = _spawns.Select(Function(s, i)
                                                                                                                             Dim v = s.Vehicle
                                                                                                                             Return $"#{i} car {s.CarId} {s.Style}: {s.State}{If(s.Error Is Nothing, "", " (" & s.Error & ")")}" &
                                                      If(v Is Nothing, "", $" at {v.Position} fwd {v.Forward} kind {v.Kind}")
                                                                                                                         End Function)
                                                                                              Return If(_spawns.Count = 0, "none", String.Join(Environment.NewLine, lines))
                                                                                          End Function))
        AddCommand("drive", "drive <carId>: drive that car (not in the garage)", Function(a) OnGame(Function() $"DriveCar: {Player.DriveCar(Integer.Parse(a.Trim()))}"))
        AddCommand("own", "back in your own car", Function(a) OnGame(Function() $"DriveOwnCar: {Player.DriveOwnCar()}"))
        AddCommand("cars", "cars <words>: the catalogue's cars matching them, with their makes", Function(a) String.Join(Environment.NewLine,
            CarCatalog.Find(a).Take(20).Select(Function(c) $"{c.Id} {c.Make} | {c.FullName}")) & $"{Environment.NewLine}({CarCatalog.All.Count} cars, {CarCatalog.All.Where(Function(c) c.Make <> "").Select(Function(c) c.Make).Distinct().Count()} makes, {CarCatalog.All.Where(Function(c) c.Make = "").Count()} without)")
        AddCommand("go", "go <x> <z>: fast travel to the road nearest there", Function(a)
                                                                                  Dim w = a.Split(" "c, StringSplitOptions.RemoveEmptyEntries)
                                                                                  Return $"FastTravel: {FastTravel(New Vector3(Single.Parse(w(0), Globalization.CultureInfo.InvariantCulture), 0, Single.Parse(w(1), Globalization.CultureInfo.InvariantCulture)))}"
                                                                              End Function)
        AddCommand("unspawn", "removes every spawned car", Function(a)
                                                               For Each s In World.SpawnedCars
                                                                   s.Remove()
                                                               Next
                                                               Return "removing"
                                                           End Function)
    End Sub

    Private Shared Function OnGame(f As Func(Of String)) As String
        Dim t = Game.RunAsync(f)
        Return If(t.Wait(5000), t.Result, "error: the game thread didn't answer in 5 s")
    End Function

    Protected Overrides Sub OnUnload()
        RemoveHandler Game.Tick, AddressOf OnTick
        RemoveHandler Camera.ViewUpdated, AddressOf Tilt
        If _open Then Toggle()
    End Sub

    ' ---- The canvas: XAML in FH2-EventLab's style ---------------------------------------------------
    '
    ' Texts: T0 the path (MAIN > CAR), T1 the place in the list (3 / 14), T2 the status line, then each row's label
    ' and value. Numbers, three a row: its orange (selected), its opacity (a row past the end is hidden), its arrows.

    Private Const Rows As Integer = 10
    Private Const TextCount As Integer = 3 + Rows * 2
    Private Const NumberCount As Integer = Rows * 4   ' per row: selected, shown, arrows, text opacity
    Private _useCanvas As Boolean
    Private _canvasMine As Boolean
    Private ReadOnly _numbers(NumberCount - 1) As Single
    Private _drawnAt As Long

    Private Const White As String = "#FFF5F5F5", Orange As String = "#FFFE5723"
    Private Const Panel As String = "#99323A41", Glass As String = "#B2101418"

    Private Shared Function N(i As Integer) As String
        Return "{Binding N" & i & "}"
    End Function

    Private Shared Function T(i As Integer) As String
        Return "{Binding T" & i & "}"
    End Function

    Private Shared Function Words(style As String, txt As String, Optional extra As String = "") As String
        Return $"<local:FZTextBlock Style=""{{StaticResource {style}}}"" Color=""{White}"" Text=""{txt}"" {extra} />"
    End Function

    Private Shared Function Box(color As String, Optional extra As String = "") As String
        Return $"<local:FZMaterial Color=""{color}"" {extra} />"
    End Function

    ' One of EventLab's arrows: a square turned 45 degrees, half of it cut off by its box.
    Private Shared Function Arrow(left As Boolean, opacity As String) As String
        Return $"<Grid Width=""8"" Height=""16"" ClipToBounds=""True"" HorizontalAlignment=""{If(left, "Left", "Right")}"" VerticalAlignment=""Center"" Opacity=""{opacity}"">" &
               $"<local:FZMaterial Color=""{White}"" Width=""11"" Height=""11"" HorizontalAlignment=""Left"" VerticalAlignment=""Center"" Margin=""{If(left, "2", "-6")},0,0,0"" RenderTransformOrigin=""0.5,0.5"">" &
               "<local:FZMaterial.RenderTransform><RotateTransform Angle=""45"" /></local:FZMaterial.RenderTransform></local:FZMaterial></Grid>"
    End Function

    Private Shared Function CanvasXaml() As String
        Dim x As New StringBuilder()
        x.Append("<Canvas><StackPanel Canvas.Left=""60"" Canvas.Top=""60"" Width=""720"">")
        ' the title, the place in the list, an orange rule, the path
        x.Append("<Grid Height=""64"">").Append(Box(Glass)).
          Append(Words("A_Style_FZTextBlock_Heading_Large_Tight", "NATIVE TRAINER", "Margin=""20,0,0,0"" VerticalAlignment=""Center""")).
          Append(Words("A_Style_FZTextBlock_HudMedium", T(1), "HorizontalAlignment=""Right"" VerticalAlignment=""Center"" Margin=""0,0,20,0""")).
          Append("</Grid>")
        x.Append("<Grid Height=""6"">").Append(Box(Orange)).Append("</Grid>")
        x.Append("<Grid Height=""40"" Margin=""0,0,0,6"">").Append(Box(Panel)).
          Append(Words("A_Style_FZTextBlock_HudMedium", T(0), "Margin=""20,0,20,0"" VerticalAlignment=""Center"" TextTrimming=""CharacterEllipsis""")).
          Append("</Grid>")
        ' the rows: dark glass, orange when selected; a label on the left, a value between arrows on the right
        For i = 0 To Rows - 1
            Dim b = i * 4
            x.Append($"<Grid Height=""44"" Margin=""0,0,0,3"" Opacity=""{N(b + 1)}"">").Append(Box(Glass)).
              Append(Box(Orange, $"Opacity=""{N(b)}""")).
              Append(Words("A_Style_FZTextBlock_Heading_Small_Tight", T(3 + i * 2), $"Margin=""20,0,20,0"" VerticalAlignment=""Center"" TextTrimming=""CharacterEllipsis"" Opacity=""{N(b + 3)}""")).
              Append("<Grid Width=""300"" HorizontalAlignment=""Right"" Margin=""0,0,14,0"">").
              Append(Arrow(True, N(b + 2))).Append(Arrow(False, N(b + 2))).
              Append(Words("A_Style_FZTextBlock_Heading_Small_Tight", T(4 + i * 2), $"HorizontalAlignment=""Center"" VerticalAlignment=""Center"" Opacity=""{N(b + 3)}""")).
              Append("</Grid></Grid>")
        Next
        ' what the last item did, and the keys
        x.Append("<Grid Height=""84"" Margin=""0,3,0,0"">").Append(Box(Panel)).Append("<Border Margin=""20,8,20,8"">").
          Append(Words("A_Style_FZTextBlock_Body_Tight", T(2), "TextWrapping=""Wrap"" VerticalAlignment=""Center""")).
          Append("</Border></Grid>")
        x.Append("<Grid Height=""36"" Margin=""0,3,0,0"">").Append(Box(Glass)).
          Append(Words("A_Style_FZTextBlock_HudSmall", "NUM 8 2  MOVE     4 6  CHANGE     5  SELECT     0  BACK     F4  CLOSE", "Margin=""20,0,0,0"" VerticalAlignment=""Center""")).
          Append("</Grid>")
        x.Append("</StackPanel></Canvas>")
        Return x.ToString()
    End Function

    Private Shared Function Bindings(xaml As String) As Integer
        Dim count = 0, at = xaml.IndexOf("{Binding", StringComparison.Ordinal)
        While at >= 0
            count += 1
            at = xaml.IndexOf("{Binding", at + 1, StringComparison.Ordinal)
        End While
        Return count
    End Function

    ' ---- Opening and closing ------------------------------------------------------------------------

    Private Sub Toggle()
        _open = Not _open
        If _open Then
            _stack.Clear()
            _stack.Add(_root)
            _useCanvas = _canvasMine AndAlso (HudLayer.Status And HudStatus.Available) <> 0
            If Not _useCanvas Then
                DebugOverlay.Visible = True
                If _status = "" Then _status = If(_canvasMine,
                    "(the HUD layer isn't available: drawn with DebugOverlay)",
                    "(reloaded: the game keeps the first copy's HUD canvas until it restarts, so this is drawn with DebugOverlay)")
            End If
            Draw(force:=True)
            If _useCanvas Then
                HudLayer.Show(HudParts.Canvas)
                If _holdGameHud Then HudLayer.HoldGameHud(True)
            End If
        Else
            If _useCanvas Then
                HudLayer.Hide()
                HudLayer.HoldGameHud(False)
            Else
                DebugOverlay.Visible = False
            End If
        End If
    End Sub

    Private Sub Say(text As String)
        _status = text
        Log(text)
    End Sub

    ' ---- Each frame: the numpad, and the menu drawn again (values change as you drive) ---------------

    Private Sub OnTick()
        If _godMode AndAlso Environment.TickCount64 >= _nextRepair Then
            _nextRepair = Environment.TickCount64 + 500
            Player.Car?.Repair()
        End If
        If Not _open Then Return
        Dim now = Environment.TickCount64
        Dim pressed = False
        For Each vk As eVKeys In [Enum].GetValues(GetType(eVKeys))
            If GameWindow.IsKeyDown(vk) Then
                Dim repeatable = vk <> eVKeys.Num5 AndAlso vk <> eVKeys.Num0
                If _wasDown.Add(vk) Then
                    _repeatAt(vk) = now + 400   ' held: repeats after 0.4 s
                    Press(vk)
                    pressed = True
                ElseIf repeatable AndAlso now >= _repeatAt(vk) Then
                    _repeatAt(vk) = now + 110
                    Press(vk)
                    pressed = True
                End If
            Else
                _wasDown.Remove(vk)
            End If
        Next
        If Not _open Then Return   ' Num0 at the top closed it
        If _useCanvas Then
            Dim st = HudLayer.Status   ' also keeps the layer's lease
            If (st And HudStatus.Taken) <> 0 Then HudLayer.Show(HudParts.Canvas)
        End If
        Draw(force:=pressed)
    End Sub

    Private Sub Press(vk As Integer)
        Dim menu = _stack(_stack.Count - 1)
        If menu.Items.Count = 0 AndAlso vk <> eVKeys.Num0 Then Return
        Try
            Select Case vk
                Case eVKeys.Num8 : Move(menu, -1)
                Case eVKeys.Num2 : Move(menu, 1)
                Case eVKeys.Num4, eVKeys.Num6
                    Dim item = menu.Items(menu.Selected)
                    If item.IsDimmed() Then Return
                    If item.Change IsNot Nothing Then item.Change(If(vk = eVKeys.Num4, -1, 1))
                Case eVKeys.Num5
                    Dim item = menu.Items(menu.Selected)
                    If item.IsDimmed() Then Return   ' greyed out (it went grey while selected, or nothing else is left)
                    If item.Submenu IsNot Nothing Then
                        Open(item.Submenu)
                    ElseIf item.Enter IsNot Nothing Then
                        item.Enter()
                    End If
                Case eVKeys.Num0
                    If _stack.Count > 1 Then _stack.RemoveAt(_stack.Count - 1) Else Toggle()
            End Select
        Catch e As Exception
            Say("error: " & e.Message)
        End Try
    End Sub

    Private Sub Open(menu As Menu)
        If menu.Build IsNot Nothing Then
            menu.Items.Clear()
            menu.Build(menu)
            menu.Selected = Math.Min(menu.Selected, Math.Max(0, menu.Items.Count - 1))
        End If
        If menu.Items.Count > 0 AndAlso menu.Items(menu.Selected).IsDimmed() Then Move(menu, 1)
        _stack.Add(menu)
    End Sub

    ' Moves the selection one step (-1 up, +1 down, wrapping), past greyed-out items. Stays put if every other item is grey.
    Private Shared Sub Move(menu As Menu, dir As Integer)
        Dim count = menu.Items.Count
        For s = 1 To count
            Dim i = ((menu.Selected + dir * s) Mod count + count) Mod count
            If Not menu.Items(i).IsDimmed() Then
                menu.Selected = i
                Return
            End If
        Next
    End Sub

    Private Shared Function Safe(f As Func(Of String)) As String
        If f Is Nothing Then Return ""
        Try
            Return If(f(), "")
        Catch e As Exception
            Return "(" & e.Message & ")"
        End Try
    End Function

    Private Sub Draw(force As Boolean)
        ' Values are read again 10 times a second (the HUD shows a text's change at most that often anyway).
        Dim now = Environment.TickCount64
        If Not force AndAlso now - _drawnAt < 100 Then Return
        _drawnAt = now
        Dim menu = _stack(_stack.Count - 1)
        Dim first = Math.Max(0, Math.Min(menu.Selected - Rows \ 2, menu.Items.Count - Rows))
        Dim path = String.Join("  »  ", _stack.Select(Function(m) m.Title.ToUpperInvariant()))
        Dim place = If(menu.Items.Count = 0, "", $"{menu.Selected + 1} / {menu.Items.Count}")
        Dim status = If(_status = "", If(menu.Items.Count = 0, "Nothing here now.", " "), _status)

        If Not _useCanvas Then
            Dim lines As New List(Of String) From {$"NATIVE TRAINER   {place}", path, ""}
            For i = first To Math.Min(menu.Items.Count, first + Rows) - 1
                Dim it = menu.Items(i)
                Dim v = Safe(it.Value)
                If it.Change IsNot Nothing Then v = $"<  {v}  >"
                lines.Add(If(i = menu.Selected, "> ", "  ") & Safe(it.Label) & If(v = "", "", "   " & v))
            Next
            lines.Add("")
            lines.Add(status)
            lines.Add("Num8/2 move   4/6 change   5 select   0 back   F4 close")
            DebugOverlay.Text = String.Join(vbLf, lines)
            Return
        End If

        HudLayer.SetText(0, path)
        HudLayer.SetText(1, place)
        HudLayer.SetText(2, status)
        For r = 0 To Rows - 1
            Dim i = first + r
            Dim b = r * 4
            If i < menu.Items.Count Then
                Dim it = menu.Items(i)
                Dim selected = i = menu.Selected
                HudLayer.SetText(3 + r * 2, Safe(it.Label))
                HudLayer.SetText(4 + r * 2, Safe(it.Value))
                _numbers(b) = If(selected, 1.0F, 0.0F)
                _numbers(b + 1) = 1
                _numbers(b + 2) = If(it.Change Is Nothing, 0.0F, If(selected, 1.0F, 0.45F))
                _numbers(b + 3) = If(it.IsDimmed(), 0.35F, 1.0F)   ' greyed out: only the text fades
            Else
                _numbers(b + 1) = 0
            End If
        Next
        HudLayer.SetNumbers(_numbers)
    End Sub

    ' ---- Item makers ------------------------------------------------------------------------------

    Private Shared Function Act(label As String, run As Action) As Item
        Return New Item With {.Label = Function() label, .Enter = run}
    End Function

    ''' <summary>A line that only shows something.</summary>
    Private Shared Function Line(label As Func(Of String)) As Item
        Return New Item With {.Label = label}
    End Function

    ''' <summary>A label and a value that only show something.</summary>
    Private Shared Function Pair(label As String, value As Func(Of String)) As Item
        Return New Item With {.Label = Function() label, .Value = value}
    End Function

    Private Function Toggle(label As String, getter As Func(Of Boolean), setter As Action(Of Boolean)) As Item
        Dim flip As Action = Sub()
                                 setter(Not getter())
                                 Say($"{label}: {If(getter(), "on", "off")}")
                             End Sub
        Return New Item With {.Label = Function() label, .Value = Function() If(getter(), "ON", "OFF"), .Enter = flip, .Change = Sub(d) flip()}
    End Function

    Private Shared Function Choice(label As String, value As Func(Of String), change As Action(Of Integer), Optional enter As Action = Nothing) As Item
        Return New Item With {.Label = Function() label, .Value = value, .Change = change, .Enter = enter}
    End Function

    Private Shared Function SubMenu(label As String, menu As Menu) As Item
        Return New Item With {.Label = Function() label, .Value = Function() "»", .Submenu = menu}
    End Function

    Private Shared Function Car() As Vehicle
        Dim c = Player.Car
        If c Is Nothing Then Throw New InvalidOperationException("no car (drive first)")
        Return c
    End Function

    Private Shared Function WithCar(f As Func(Of Vehicle, String)) As Func(Of String)
        Return Function()
                   Dim c = Player.Car
                   Return If(c Is Nothing, "-", f(c))
               End Function
    End Function

    ' ---- The menus ----------------------------------------------------------------------------------

    Private Function BuildMenus() As Menu
        Dim root As New Menu("Main")
        root.Items.Add(SubMenu("Player", PlayerMenu()))
        root.Items.Add(SubMenu("Car", CarMenu()))
        root.Items.Add(SubMenu("World", WorldMenu()))
        root.Items.Add(SubMenu("Teleport", TeleportMenu()))
        root.Items.Add(SubMenu("Misc", MiscMenu()))
        Return root
    End Function

    Private Function PlayerMenu() As Menu
        Dim m As New Menu("Player")
        m.Items.Add(Choice("Add credits", Function() _creditStep.ToString("N0"),
                           Sub(d) _creditStep = Math.Clamp(If(d > 0, _creditStep * 10, _creditStep \ 10), 1000, 10_000_000),
                           Sub()
                               Player.Credits += _creditStep
                               Say($"credits now {Player.Credits:N0}")
                           End Sub))
        m.Items.Add(Act("Add 1 skill point", Sub()
                                                 Player.SkillPoints += 1
                                                 Say($"skill points now {Player.SkillPoints}")
                                             End Sub))
        m.Items.Add(Choice("Add XP", Function() _xpStep.ToString("N0"),
                           Sub(x) _xpStep = Math.Clamp(If(x > 0, _xpStep * 10, _xpStep \ 10), 1000, 100000),
                           Sub()
                               Dim playerXP = Profile.GetInt("Main/XP")
                               Profile.SetInt("Main/XP", playerXP + _xpStep)
                               Say($"xp now {Profile.GetInt("Main/XP")}")
                           End Sub))
        m.Items.Add(Choice("Add Wheelspin", Function() _tombolaStep.ToString("N0"),
                           Sub(x) _tombolaStep = Math.Clamp(If(x > 0, _tombolaStep * 2, _tombolaStep \ 2), 1, 100),
                           Sub()
                               GiveTombolaSpins(_tombolaStep)
                               Say($"wheelspin now {TombolaSpins()}")
                           End Sub))
        m.Items.Add(Choice("Wheelspin Scale", Function() _tombolaScale.ToString("F1"),
                           Sub(x) _tombolaScale = Math.Clamp(If(x > 0F, _tombolaScale + 0.2F, _tombolaScale - 0.2F), 1.0F, 100.0F),
                           Sub()
                               TombolaPrizeScale() = _tombolaScale
                               Say($"wheelspin now {_tombolaScale:F1}")
                           End Sub))
        Return m
    End Function

    Private Function CarMenu() As Menu
        Dim m As New Menu("Car")
        m.Items.Add(Toggle("God Mode", Function() _godMode, Sub(v) _godMode = v))
        m.Items.Add(Act("Repair", Sub()
                                      Car().Repair()
                                      Say("repaired")
                                  End Sub))
        m.Items.Add(Choice("Headlights", WithCar(Function(c) If(c.HeadlightsAutomatic, "AUTO", If(c.HeadlightsOn, "ON", "OFF"))),
                           Sub(d)
                               Dim c = Car()
                               ' auto -> on -> off -> auto
                               If c.HeadlightsAutomatic Then
                                   c.HeadlightsOn = True
                               ElseIf c.HeadlightsOn Then
                                   c.HeadlightsOn = False
                               Else
                                   c.HeadlightsAutomatic = True
                               End If
                               c.HeadlightBeamsInDaylight = True
                           End Sub))
        m.Items.Add(Choice("Indicators", WithCar(Function(c) c.Indicators.ToString()),
                           Sub(d)
                               Dim c = Car()
                               c.Indicators = CType((CInt(c.Indicators) + d + 4) Mod 4, Indicators)
                           End Sub))
        Dim parts As New Menu("Parts") With {.Build = Sub(pm)
                                                          Dim c = Player.Car
                                                          If c Is Nothing Then Return
                                                          For Each p In [Enum].GetValues(Of CarPart)()
                                                              Dim part = p
                                                              If c.HasPart(part) Then pm.Items.Add(Act($"Toggle {part}", Sub() Say($"{part}: {Car().TogglePart(part)}")))
                                                          Next
                                                          'pm.Items.Add(Act("Log the car's animations", Sub() Say(String.Join(" ", Car().Animations))))
                                                      End Sub}
        m.Items.Add(SubMenu("Doors, roof, parts", parts))
        m.Items.Add(SubMenu("Spawn a car", SpawnMenu()))
        Dim sides = {"Front", "Back", "Left", "Right"}
        m.Items.Add(Choice("Damage side (5 to dent)", Function() sides(CInt(_damageSide)), Sub(d) _damageSide = DirectCast((CInt(_damageSide) + d + 4) Mod 4, eDamageSide), Sub() Dent()))
        m.Items.Add(Choice("Damage strength (5 to dent)", Function() _damageStrength.ToString("F0"),
                           Sub(d) _damageStrength = Math.Clamp(_damageStrength + If(_damageStrength >= 20, d * 10, d * 2), 2, 100),
                           Sub() Dent()))
        m.Items.Add(Toggle("AI drives (in a race)", Function() Player.Car IsNot Nothing AndAlso Player.Car.AiDriving, Sub(v) Car().AiDriving = v))
        m.Items.Add(Toggle("Exhaust flames", Function() Player.Car IsNot Nothing AndAlso Player.Car.ExhaustFlames, Sub(v) Car().ExhaustFlames = v))
        m.Items.Add(Act("Backfire", Sub() Car().Backfire(0.3F)))

        Return m
    End Function

    Private Sub Dent()
        Dim points = {New Vector3(0, 0.45F, 2), New Vector3(0, 0.45F, -2), New Vector3(-0.85F, 0.4F, 0), New Vector3(0.85F, 0.4F, 0)}
        Say($"ApplyDamage: {Car().ApplyDamage(points(_damageSide), _damageStrength)}")
    End Sub

    Private Function WorldMenu() As Menu
        Dim m As New Menu("World")
        m.Items.Add(Choice("Weather (5 to set)",
                           Function()
                               Dim list = World.WeatherPresets
                               Return If(list.Count = 0, "?", list(Math.Clamp(_weatherIndex, 0, list.Count - 1)).Name)
                           End Function,
                           Sub(d) _weatherIndex = (_weatherIndex + d + Math.Max(1, World.WeatherPresets.Count)) Mod Math.Max(1, World.WeatherPresets.Count),
                           Sub()
                               Dim name = World.WeatherPresets(_weatherIndex).Name
                               Say($"SetWeather({name}): {World.SetWeather(name)}")
                           End Sub))

        m.Items.Add(Act("Release the weather", Sub()
                                                   World.ReleaseWeather()
                                                   Say("weather released")
                                               End Sub))
        m.Items.Add(Choice("Time of day", Function() World.TimeOfDay.ToString("hh\:mm"),
                           Sub(d) World.TimeOfDay = World.TimeOfDay + TimeSpan.FromHours(d)))
        m.Items.Add(Choice("Time pace", Function() $"{World.TimeScale:0.##}x",
                           Sub(d) World.TimeScale = Math.Max(0, If(d > 0, If(World.TimeScale = 0, 1, World.TimeScale * 2), If(World.TimeScale <= 1, 0, World.TimeScale / 2)))))
        m.Items.Add(Toggle("Traffic", Function() World.TrafficEnabled, Sub(v) World.TrafficEnabled = v))
        m.Items.Add(Toggle("Free-roam Drivatars", Function() World.FreeRoamDrivatarsEnabled, Sub(v) World.FreeRoamDrivatarsEnabled = v))

        Return m
    End Function

    Private Function SpawnMenu() As Menu
        Dim m As New Menu("Spawn a car")
        Dim cars = CarCatalog.All.OrderBy(Function(c) c.Make).ThenBy(Function(c) c.FullName).ToList()
        Dim pick = Function() If(cars.Count = 0, Nothing, cars(_spawnIndex Mod cars.Count))
        ' Car > a make > its cars (sorted by make, then name); 5 picks one and goes back here.
        Dim choose As New Menu("Car") With {.Build = Sub(cm)
                                                         For Each grp In cars.Select(Function(c, i) (c, i)).GroupBy(Function(x) If(x.c.Make <> "", x.c.Make, Char.ToUpperInvariant(x.c.FullName.FirstOrDefault(Function(ch) Char.IsLetterOrDigit(ch))).ToString())).OrderBy(Function(g) g.Key)
                                                             Dim letter As New Menu(grp.Key)
                                                             For Each x In grp
                                                                 Dim entry = x
                                                                 letter.Items.Add(New Item With {
                        .Label = Function() entry.c.FullName,
                        .Value = Function() If(entry.i = _spawnIndex, "PICKED", ""),
                        .Enter = Sub()
                                     _spawnIndex = entry.i
                                     Say($"picked {entry.c.FullName}")
                                     While _stack.Count > 1 AndAlso _stack(_stack.Count - 1) IsNot m
                                         _stack.RemoveAt(_stack.Count - 1)
                                     End While
                                 End Sub})
                                                             Next
                                                             cm.Items.Add(New Item With {.Label = Function() letter.Title, .Value = Function() $"{letter.Items.Count} »", .Submenu = letter})
                                                         Next
                                                     End Sub}
        m.Items.Add(New Item With {.Label = Function() "Car", .Value = Function() If(pick()?.FullName, "(no cars)"), .Submenu = choose})
        m.Items.Add(Act("Pick the car I'm in", Sub()
                                                   Dim i = cars.FindIndex(Function(c) c.Id = Car().ModelId)
                                                   If i >= 0 Then _spawnIndex = i
                                                   Say($"picked {pick()?.FullName}")
                                               End Sub))
        m.Items.Add(Choice("Style", Function() _spawnStyle.ToString(), Sub(d) _spawnStyle = If(_spawnStyle = SpawnStyle.Parked, SpawnStyle.Traffic, SpawnStyle.Parked)))
        m.Items.Add(Act("Spawn it ahead", Sub()
                                              Dim c = Car()
                                              Dim info = pick()
                                              If info Is Nothing Then Return
                                              Dim fwd = c.ForwardFlat
                                              If fwd = Vector3.Zero Then fwd = Vector3.UnitZ
                                              ' Parked facing back at you, traffic the way you face (it drives off, not into you); a little above the road so it
                                              ' drops onto it; each one 6 m further on.
                                              _spawns.Add(World.SpawnCar(info.Id, c.Position + fwd * (10 + 6 * World.SpawnedCars.Count) + Vector3.UnitY * 0.5F, If(_spawnStyle = SpawnStyle.Traffic, fwd, -fwd), _spawnStyle))
                                              Say($"spawning {info.FullName} ({_spawnStyle})")
                                          End Sub))
        m.Items.Add(Act("Give it to me (garage)", Sub()
                                                      Dim info = pick()
                                                      If info Is Nothing Then Return
                                                      If Garage.IsFull Then Say("the garage is full") : Return
                                                      Dim id = Garage.Add(info)
                                                      Say(If(id > 0, $"{info.FullName} added to the garage (id {id})", $"the game didn't add {info.FullName}"))
                                                  End Sub))
        m.Items.Add(Act("Drive it", Sub()
                                        Dim info = pick()
                                        If info Is Nothing Then Return
                                        Say($"DriveCar({info.FullName}): {Player.DriveCar(info.Id)}")
                                    End Sub))
        m.Items.Add(Act("Back to my own car", Sub() Say($"DriveOwnCar: {Player.DriveOwnCar()}")))
        m.Items.Add(Pair("Last", Function()
                                     If _spawns.Count = 0 Then Return "-"
                                     Dim s = _spawns(_spawns.Count - 1)
                                     Return If(s.State = SpawnedCarState.Failed, $"failed: {s.Error}", s.State.ToString())
                                 End Function))
        m.Items.Add(Pair("In the world", Function() World.SpawnedCars.Count.ToString()))
        m.Items.Add(Act("Remove the last", Sub()
                                               Dim live = World.SpawnedCars
                                               If live.Count = 0 Then Say("none to remove") : Return
                                               live(live.Count - 1).Remove()
                                               Say("removing the last one")
                                           End Sub))
        m.Items.Add(Act("Remove all", Sub()
                                          For Each s In World.SpawnedCars
                                              s.Remove()
                                          Next
                                          Say("removing them all")
                                      End Sub))
        m.Items.Add(Toggle("Traffic (off makes room)", Function() World.TrafficEnabled, Sub(v) World.TrafficEnabled = v))
        Return m
    End Function

    Private Function TeleportMenu() As Menu
        Dim m As New Menu("Teleport")
        m.Items.Add(Act("To the waypoint", Sub()
                                               Dim w = World.Waypoint
                                               If Not w.HasValue Then Say("set a waypoint on the map first") : Return
                                               Player.TeleportTo(w.Value)
                                               Say("teleported")
                                           End Sub))
        If Not _ff Then   ' Fast & Furious has one map, and its own career
            m.Items.Add(Pair("Map", Function() World.Map.ToString()))
            m.Items.Add(Act("Travel to Storm Island", Sub() Say($"TravelTo(StormIsland): {World.TravelTo(GameMap.StormIsland)}")))
            m.Items.Add(Act("Travel to the mainland", Sub() Say($"TravelTo(Mainland): {World.TravelTo(GameMap.Mainland)}")))
        End If
        m.Items.Add(Act("Fast travel to the waypoint (loading screen)", Sub()
                                                                            Dim w = World.Waypoint
                                                                            If Not w.HasValue Then Say("set a waypoint on the map first") : Return
                                                                            Say($"FastTravel: {FastTravel(w.Value)}")
                                                                        End Sub))
        ' One menu per kind: every one of them on this map, nearest first; 5 fast-travels there (its loading screen).
        If _ff Then Return m
        For Each d In [Enum].GetValues(Of Destination)()
            Dim dest = d
            m.Items.Add(SubMenu(KindName(dest), New Menu(KindName(dest)) With {.Build = Sub(pm) BuildPlaces(pm, dest)}))
        Next
        m.Items.Add(Toggle("Route to nearest (next launch)", Function() IO.File.Exists(_iniPath) AndAlso IO.File.ReadAllText(_iniPath).Contains("Routes=1"),
                           Sub(v)
                               IO.File.WriteAllText(_iniPath, "[NativeTrainer]" & vbCrLf & "Routes=" & If(v, "1", "0") & vbCrLf)
                               If v Then Say("from the next launch; FH2 ANNA's own routes go off while it's on")
                           End Sub))
        Return m
    End Function

    Private Shared Function KindName(d As Destination) As String
        Select Case d
            Case Destination.Event : Return "Events"
            Case Destination.BucketList : Return "Bucket lists"
            Case Destination.RoadTrip : Return "Road trip stops"
            Case Destination.BonusBoard : Return "Bonus boards"
            Case Else : Return "Barn finds"
        End Select
    End Function

    Private Sub BuildPlaces(pm As Menu, dest As Destination)
        If Not _routes Then
            pm.Items.Add(Line(Function() "Needs 'Route to nearest' on (Teleport menu), then a restart"))
            Return
        End If
        pm.Items.Add(Act("Route to the nearest", Sub() Say($"RouteToNearest({dest}): {World.RouteToNearest(dest)}")))
        Dim here = If(Player.Car?.Position, Vector3.Zero)
        Dim places = World.Places(dest).OrderBy(Function(p) Vector3.Distance(p.Position, here)).ToList()
        Log($"Places({dest}): {places.Count}")
        Dim n = 0
        For Each pl In places
            Dim place = pl
            n += 1
            Dim label = PlaceName(place, n)
            pm.Items.Add(New Item With {
                .Label = Function() label,
                .Value = Function()
                             Dim c = Player.Car
                             Dim km = If(c Is Nothing, "", $"{Vector3.Distance(place.Position, c.Position) / 1000:F1} km")
                             Return If(place.State = PlaceState.Available, km, $"{km} {StateWord(place.State)}")
                         End Function,
                .Dimmed = Function() place.State = PlaceState.Hidden,
                .Enter = Sub() Say($"FastTravel to {label} {place.Position}: {FastTravel(place.Position)}")})
        Next
        If places.Count = 0 Then pm.Items.Add(Line(Function() "(none found on this map)"))
    End Sub

    Private Shared Function StateWord(s As PlaceState) As String
        Select Case s
            Case PlaceState.Hidden : Return "(hidden)"
            Case PlaceState.Done : Return "(done)"
            Case Else : Return "(?)"
        End Select
    End Function

    Private Shared Function PlaceName(p As Place, n As Integer) As String
        If p.Kind = Destination.BarnFind Then
            Dim car = CarCatalog.Get(p.Id)
            If car IsNot Nothing Then Return car.FullName
        End If
        Dim name = If(p.Name, "").Replace("_", " ").Trim()
        If name = "" Then Return $"{p.Kind} {n}"
        Dim words = name.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)
        For i = 0 To words.Length - 1
            words(i) = Char.ToUpperInvariant(words(i)(0)) & words(i).Substring(1)
        Next
        Return String.Join(" ", words)
    End Function

    Private Function MiscMenu() As Menu
        Dim m As New Menu("Misc")

        Dim cam As New Menu("Camera")
        cam.Items.Add(Choice("Field of view", Function() $"{Camera.FovScale:0.0#}x", Sub(d) Camera.FovScale = Camera.FovScale + d * 0.1F))
        cam.Items.Add(Choice("Shake", Function() Camera.Shake.ToString("0.0"), Sub(d) Camera.Shake = Math.Max(0, Camera.Shake + d * 0.5F)))
        cam.Items.Add(Choice("Tilt", Function() $"{_tilt:0}°", Sub(d) _tilt += d * 5))
        cam.Items.Add(Act("Flash", Sub() Say($"Flash: {Camera.Flash()}")))
        cam.Items.Add(Choice("Replay shot (5 to show)", Function() _shot.ToString(), Sub(d) _shot = CByte(Math.Clamp(_shot + d, 0, 40)), Sub() Say($"ShowReplayShot({_shot}): {Camera.ShowReplayShot(_shot)}")))
        m.Items.Add(SubMenu("Camera", cam))

        Dim radioMenu As New Menu("Radio")
        radioMenu.Items.Add(Choice("Tune to (5)",
                                   Function()
                                       Dim st = Radio.Stations
                                       Return If(st.Count = 0, "?", st(Math.Clamp(_stationIndex, 0, st.Count - 1)))
                                   End Function,
                                   Sub(d) _stationIndex = (_stationIndex + d + Math.Max(1, Radio.Stations.Count)) Mod Math.Max(1, Radio.Stations.Count),
                                   Sub()
                                       Dim name = Radio.Stations(_stationIndex)
                                       Say($"SetStation({name}): {Radio.SetStation(name)}")
                                   End Sub))
        radioMenu.Items.Add(Act("Next station", Sub() Say($"Next: {Radio.Next()}")))
        radioMenu.Items.Add(Act("Station before", Sub() Say($"Previous: {Radio.Previous()}")))
        m.Items.Add(SubMenu("Radio", radioMenu))
        m.Items.Add(Toggle("Keep running unfocused", Function() GameWindow.KeepRunningUnfocused, Sub(v) GameWindow.KeepRunningUnfocused = v))
        m.Items.Add(Toggle("Block FH2 ANNA", Function() ANNA.IsBlocked, Sub(v) Say($"SetBlocked: {ANNA.SetBlocked("NativeTrainer", v)}")))
        'm.Items.Add(Act("Read a game file (SurfaceTypes.xml)", Sub()
        '                                                           Dim data = ModPlatform.ReadGameFile("Physics/SurfaceTypes.xml")
        '                                                           Say(If(data Is Nothing, "not there", $"{data.Length} bytes"))
        '                                                       End Sub))
        Return m
    End Function

    Private Shared _mapName As IntPtr
    Private Shared Function MapName() As IntPtr
        If _mapName = IntPtr.Zero Then _mapName = GameCode.NewStdString("map")
        Return _mapName
    End Function

    ' Rolls the driving camera _tilt degrees about the way it looks.
    Private Sub Tilt(v As CameraView)
        If _tilt = 0 Then Return
        Dim a = _tilt * MathF.PI / 180
        Dim r = v.Right, u = v.Up
        v.Right = r * MathF.Cos(a) + u * MathF.Sin(a)
        v.Up = u * MathF.Cos(a) - r * MathF.Sin(a)
    End Sub
End Class
