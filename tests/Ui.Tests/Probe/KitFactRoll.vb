Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Reflection
Imports Xunit

Public Class KitFactRoll

    Private Shared ReadOnly Roll As String()() = {
        New String() {"K1", "method", "K1_OpenRowIsPixelIdentical"},
        New String() {"K2", "class", "ColumnDistributorFacts"},
        New String() {"K3", "class", "KeyedSyncFacts"},
        New String() {"K3", "class", "KitListFacts"},
        New String() {"K4", "class", "KitAskFacts"},
        New String() {"K5", "method", "K5_LiveSwitch_KeepsWindowAndState"},
        New String() {"K6", "method", "KitText_access_text_vectors"},
        New String() {"K7", "class", "KitListFacts"}
    }

    ''' <summary>The test assembly holds, for each of K1 .. K7, the test class or method of table 4.0.3.</summary>
    <Fact> <Trait("Kind", "UiKit")>
    Public Sub EveryKitFactExists()
        Dim types As Type() = GetType(KitFactRoll).Assembly.GetTypes()
        Dim missing As New List(Of String)()

        For Each entry As String() In Roll
            Dim code As String = entry(0)
            Dim kind As String = entry(1)
            Dim name As String = entry(2)

            If String.Equals(kind, "class", StringComparison.Ordinal) Then
                Dim found As Boolean = False
                For Each t As Type In types
                    If String.Equals(t.Name, name, StringComparison.Ordinal) AndAlso HasFactMethod(t) Then
                        found = True
                        Exit For
                    End If
                Next
                If Not found Then
                    missing.Add($"{code}: no test class {name}")
                End If
            Else
                Dim found As Boolean = False
                For Each t As Type In types
                    Dim m As MethodInfo = t.GetMethod(name, BindingFlags.Public Or BindingFlags.Instance Or BindingFlags.Static)
                    If m IsNot Nothing AndAlso m.GetCustomAttributes(GetType(FactAttribute), inherit:=True).Length > 0 Then
                        found = True
                        Exit For
                    End If
                Next
                If Not found Then
                    missing.Add($"{code}: no test method {name}")
                End If
            End If
        Next

        Assert.True(missing.Count = 0, String.Join(Environment.NewLine, missing))
    End Sub

    Private Shared Function HasFactMethod(t As Type) As Boolean
        For Each m As MethodInfo In t.GetMethods(BindingFlags.Public Or BindingFlags.Instance Or BindingFlags.Static)
            If m.GetCustomAttributes(GetType(FactAttribute), inherit:=True).Length > 0 Then
                Return True
            End If
        Next
        Return False
    End Function

End Class
