Public NotInheritable Class Menu
    Public Title As String
    Public ReadOnly Items As New List(Of Item)
    Public Selected As Integer
    Public Build As Action(Of Menu)        ' for menus whose items change (race, parts): run as it opens
    Public Sub New(title As String)
        Me.Title = title
    End Sub
End Class

Public NotInheritable Class Item
    Public Label As Func(Of String)
    Public Value As Func(Of String)       ' on the right; Nothing for none
    Public Enter As Action
    Public Change As Action(Of Integer)   ' -1 left, +1 right; rows with one show arrows
    Public Submenu As Menu
    Public Dimmed As Func(Of Boolean)     ' greyed out and skipped while it returns True; Nothing for never

    Public Function IsDimmed() As Boolean
        If Dimmed Is Nothing Then Return False
        Try
            Return Dimmed()
        Catch
            Return False
        End Try
    End Function
End Class