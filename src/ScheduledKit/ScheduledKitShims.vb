Option Strict On

Imports System.Globalization
Imports System.Text.RegularExpressions

' FMSWIN-0941. The shared viewer files compiled by this library name the viewer's Localization, AppFileLogger,
' App_name and Second_App_Name. Inside the library those names resolve here (the project imports this namespace;
' no consumer does), and every one forwards to the host seam, so the files compile unchanged in the viewer too.
' FMSWIN-0942: the scheduled engine compiles here as well and reads its words from the library's own table.

Namespace Shims

    ''' <summary>The string lookup of the library: its own table (<see cref="ScheduledKitStrings"/>) in the host's UI
    ''' language. A key the table does not have returns the Russian source, as in every SZA string layer.</summary>
    Friend Module Localization
        ''' <summary>The language the host shows, as a code of the table ("en" when the host names none or another).</summary>
        Public ReadOnly Property CurrentCode As String
            Get
                Dim code As String = ""
                Try
                    code = ScheduledKitHost.Current.UiLanguage
                Catch
                End Try
                Return ScheduledKitStrings.Codes(ScheduledKitStrings.ColumnOf(code))
            End Get
        End Property

        Public Function T(key As String) As String
            Return ScheduledKitStrings.Lookup(key, CurrentCode)
        End Function

        Public Function TF(key As String, ParamArray args() As Object) As String
            Return SafeFormat(T(key), args)
        End Function

        ''' <summary>The host's visible name as the value of a "{0}" in the words (FMSWIN-0948); the process name when the
        ''' host names none, and safe inside a right-to-left line.</summary>
        Public Function HostName() As String
            Dim name As String = ScheduledKitHost.Current.ProductName
            If String.IsNullOrWhiteSpace(name) Then name = System.Diagnostics.Process.GetCurrentProcess().ProcessName
            Return LtrValue(name)
        End Function

        Private ReadOnly RightToLeftCodes As String() = {"ar", "ur"}

        ''' <summary>True for the right-to-left languages of the table (Arabic, Urdu).</summary>
        Public Function IsRightToLeft() As Boolean
            Return Array.IndexOf(RightToLeftCodes, CurrentCode) >= 0
        End Function

        ''' <summary>A value that always reads left to right (a path, a name, a time) made safe inside a right-to-left
        ''' line: wrapped in LRE..PDF, as the host layers do (localization rule of ticket L0292). Other languages get it
        ''' back untouched.</summary>
        Public Function LtrValue(value As String) As String
            If String.IsNullOrEmpty(value) OrElse Not IsRightToLeft() Then Return value
            Return ChrW(&H202A) & value & ChrW(&H202C)
        End Function

        ''' <summary>The text with the marks of <see cref="LtrValue"/> taken off.</summary>
        Public Function PlainValue(text As String) As String
            If String.IsNullOrEmpty(text) Then Return text
            Return text.Replace(ChrW(&H202A), "").Replace(ChrW(&H202C), "")
        End Function

        ''' <summary>String.Format that never throws on a translation with a placeholder the arguments lack: the missing
        ''' ones render empty.</summary>
        Public Function SafeFormat(pattern As String, args As Object()) As String
            If pattern Is Nothing Then Return String.Empty
            If args Is Nothing Then args = New Object() {}
            Try
                Return String.Format(CultureInfo.CurrentCulture, pattern, args)
            Catch ex As FormatException
            End Try
            Dim highest As Integer = -1
            For Each m As Match In Regex.Matches(pattern, "\{(\d{1,2})(?:[,:][^}]*)?\}")
                highest = Math.Max(highest, Integer.Parse(m.Groups(1).Value, CultureInfo.InvariantCulture))
            Next
            If highest >= args.Length Then
                Dim padded(highest) As Object
                Array.Copy(args, padded, args.Length)
                For i As Integer = args.Length To highest
                    padded(i) = String.Empty
                Next
                Try
                    Return String.Format(CultureInfo.CurrentCulture, pattern, padded)
                Catch ex As FormatException
                End Try
            End If
            Return pattern
        End Function
    End Module

    ''' <summary>The log of the library: one line to <see cref="IScheduledKitHost.Log"/>, in the shape the Share
    ''' Manager's own logger wrote before.</summary>
    Friend Module AppFileLogger
        Public Sub WriteLine(message As String)
            Try
                ScheduledKitHost.Current.Log(message)
            Catch
            End Try
        End Sub

        Private Function Stamp() As String
            Return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
        End Function

        ''' <summary>One line with a time stamp.</summary>
        Public Sub LogStamped(message As String)
            WriteLine(Stamp() & " " & message)
        End Sub

        Public Sub LogException(context As String, ex As Exception)
            If ex Is Nothing Then
                WriteLine(Stamp() & " " & context)
                Return
            End If
            WriteLine(Stamp() & " " & context & ": " & If(ScheduledServiceRuntime.IsServiceProcess, ex.GetType().Name, ex.ToString()))
        End Sub

        ''' <summary>The version of the program that hosts the library ("unknown" when it cannot be read).</summary>
        Public Function VersionText() As String
            Try
                Dim v As String = System.Windows.Forms.Application.ProductVersion
                Return If(String.IsNullOrEmpty(v), "unknown", v)
            Catch
                Return "unknown"
            End Try
        End Function
    End Module

    ''' <summary>The VB settings coordinates of the linked resource layer (the resource list and, beside it, the
    ''' credential handles), asked of the host: its resource registry pair (FMSWIN-0961), never its settings pair.</summary>
    Friend Module ProductSettings
        Public ReadOnly Property App_name As String
            Get
                Return ScheduledKitHost.Current.ResourceRegistryApplication
            End Get
        End Property

        Public ReadOnly Property Second_App_Name As String
            Get
                Return ScheduledKitHost.Current.ResourceRegistrySection
            End Get
        End Property

        ''' <summary>FMSWIN-0961: True when the resource registry is the host's own hive (its resource pair is its
        ''' settings pair; registry key names compare without case). A host that reads another program's registry
        ''' does not own it.</summary>
        Public Function OwnsResourceRegistry() As Boolean
            Dim host As IScheduledKitHost = ScheduledKitHost.Current
            Return String.Equals(host.ResourceRegistryApplication, host.SettingsApplication, StringComparison.OrdinalIgnoreCase) AndAlso
                   String.Equals(host.ResourceRegistrySection, host.SettingsSection, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>FMSWIN-0961: refuses a write into a resource registry the host does not own. The pin-changed mark
        ''' of a run is the one write that goes around it (<c>ScheduledResourceRegistry.PinMarkWrite</c>).</summary>
        Public Sub RequireResourceRegistryOwner()
            If Not OwnsResourceRegistry() Then
                Throw New InvalidOperationException("The resource registry belongs to another program; this host only reads it.")
            End If
        End Sub
    End Module

    ''' <summary>FMSWIN-0942: the VB settings the scheduled engine has always kept - the scheduled switches under the
    ''' host's own coordinates (<see cref="IScheduledKitHost.SettingsApplication"/> / <see cref="IScheduledKitHost.SettingsSection"/>,
    ''' the Share Manager's own hive; never the resource registry pair, FMSWIN-0961) and the remote schedule consent at
    ''' its frozen place. One door, so a host's store is never reached any other way; values and places are unchanged
    ''' from the Share Manager's own reads.</summary>
    Friend Module EngineSettings
        Public Function Read(key As String, fallback As String) As String
            Dim host As IScheduledKitHost = ScheduledKitHost.Current
            Return ReadAt(host.SettingsApplication, host.SettingsSection, key, fallback)
        End Function

        Public Sub Write(key As String, value As String)
            Dim host As IScheduledKitHost = ScheduledKitHost.Current
            WriteAt(host.SettingsApplication, host.SettingsSection, key, value)
        End Sub

        Public Function ReadAt(application As String, section As String, key As String, fallback As String) As String
            Return ScheduledRegistry.ReadSetting(application, section, key, fallback)
        End Function

        Public Sub WriteAt(application As String, section As String, key As String, value As String)
            ScheduledRegistry.WriteSetting(application, section, key, value)
        End Sub
    End Module

    ''' <summary>The one constant of the viewer's FileManager that ResourceTransfer names: the extension of an in-flight
    ''' copy. Frozen with the viewer's own (ScheduledResourceTests); the Share Manager's FileManager module reads it here.</summary>
    Friend Module FileManager
        Friend Const Partial_Move_Suffix As String = ".fms-part"
    End Module

End Namespace
