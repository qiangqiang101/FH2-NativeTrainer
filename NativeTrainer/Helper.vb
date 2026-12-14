Imports System.Runtime.CompilerServices
Imports System.Runtime.InteropServices

Module Helper

    ' A game module by its type (the RVA of its GetTypeId), through the world a known module points to.
    Private Function FindModule(typeIdRva As Integer) As IntPtr
        Dim b = ModPlatform.GameBase
        Dim owner = If(GameObjects.CarSpawner <> IntPtr.Zero, GameObjects.CarSpawner, GameObjects.CareerNavigation)
        If owner = IntPtr.Zero Then Return IntPtr.Zero
        Dim world = Marshal.ReadIntPtr(owner + &H30)            ' the module's (weak) pointer to its world
        If world = IntPtr.Zero Then Return IntPtr.Zero
        Dim typeId = GameCode.CallAddress(b + typeIdRva)
        Dim found(15) As Byte                                   ' a shared_ptr: the module, its counter
        GameCode.CallAddress(b + &H21D7C0, world + &HF8, found, typeId)
        Dim ctrl = CType(BitConverter.ToInt64(found, 8), IntPtr)
        If ctrl <> IntPtr.Zero Then Marshal.WriteInt32(ctrl + 8, Marshal.ReadInt32(ctrl + 8) - 1)   ' give its reference back
        Return CType(BitConverter.ToInt64(found, 0), IntPtr)
    End Function

    Private Const TombolaModuleType = &H6EE540, EconomyModuleType = &H557250

    ' Tombola spins
    Public Function TombolaSpins() As Integer
        Dim t = FindModule(TombolaModuleType)
        Return If(t = IntPtr.Zero, -1, Marshal.ReadInt32(Marshal.ReadIntPtr(t + &H50) + &H14))
    End Function

    ' Gives (or, negative, takes) spins the game's way: TombolaModule::GiveSpin, which also saves it.
    Public Sub GiveTombolaSpins(n As Integer)
        Dim t = FindModule(TombolaModuleType)
        If t <> IntPtr.Zero Then GameCode.CallAddress(ModPlatform.GameBase + &H6EF740, t, n)
    End Sub

    ' Tombola prize scale
    Public Property TombolaPrizeScale As Single
        Get
            Dim e = FindModule(EconomyModuleType)
            Return If(e = IntPtr.Zero, Single.NaN, BitConverter.Int32BitsToSingle(Marshal.ReadInt32(e + &H2E8)))
        End Get
        Set(value As Single)
            Dim e = FindModule(EconomyModuleType)
            If e <> IntPtr.Zero Then Marshal.WriteInt32(e + &H2E8, BitConverter.SingleToInt32Bits(value))
        End Set
    End Property

    ' The car's mechanical ("simulation") damage, 0..1 each. Game thread only.
    Private Function F(p As IntPtr, offset As Integer) As Single
        Return BitConverter.Int32BitsToSingle(Marshal.ReadInt32(p + offset))
    End Function

    <Extension>
    Public Function CarDamage(car As Vehicle) As (Parts As Single(), Wheels As Single(,))
        Dim body = Marshal.ReadIntPtr(car.Handle + &H4C08)          ' the physics body
        ' The 8 part values: which is engine, transmission... isn't known yet (see below).
        Dim parts = {&HBA8, &HBB0, &H1C, &H150, &H101C, &H1024, &H102C, &HA94}.
                    Select(Function(o) F(body, o)).ToArray()
        Dim wheels(3, 2) As Single
        For i = 0 To 3
            wheels(i, 0) = F(body, &H1200 + i * &H4B0)
            wheels(i, 1) = F(body, &H1350 + i * &H4B0)
            wheels(i, 2) = F(body, &H1358 + i * &H4B0)
        Next
        Return (parts, wheels)
    End Function

End Module
