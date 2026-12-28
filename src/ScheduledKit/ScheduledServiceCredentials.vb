Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.ComponentModel
Imports System.Runtime.InteropServices
Imports System.Security.Principal

''' <summary>Used only inside the elevated helper. The password is never converted into a managed string.</summary>
Friend NotInheritable Class ScheduledServiceCredentials
    Private Const InsufficientBuffer As UInteger = 122UI
    Private Const GenericCredentials As UInteger = 1UI
    Private Const InteractiveLogon As Integer = 2
    Private Const PolicyCreateAccount As UInteger = &H10UI
    Private Const PolicyLookupNames As UInteger = &H800UI
    Private Const ServiceLogonRight As String = "SeServiceLogonRight"

    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Private Structure CredUiInfo
        Public Size As Integer
        Public Parent As IntPtr
        <MarshalAs(UnmanagedType.LPWStr)> Public Message As String
        <MarshalAs(UnmanagedType.LPWStr)> Public Caption As String
        Public Banner As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure LsaObjectAttributes
        Public Length As UInteger
        Public RootDirectory As IntPtr
        Public ObjectName As IntPtr
        Public Attributes As UInteger
        Public SecurityDescriptor As IntPtr
        Public SecurityQualityOfService As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure LsaUnicodeString
        Public Length As UShort
        Public MaximumLength As UShort
        Public Buffer As IntPtr
    End Structure

    <DllImport("credui.dll", EntryPoint:="CredPackAuthenticationBufferW", CharSet:=CharSet.Unicode, ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function CredPackAuthenticationBuffer(flags As UInteger, userName As String, password As String,
                                                         output As IntPtr, ByRef bytes As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("credui.dll", EntryPoint:="CredUIPromptForWindowsCredentialsW", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Private Shared Function CredUIPromptForWindowsCredentials(ByRef info As CredUiInfo, authError As UInteger,
        ByRef authPackage As UInteger, input As IntPtr, inputSize As UInteger, ByRef output As IntPtr,
        ByRef outputSize As UInteger, IntPtrSave As IntPtr, flags As UInteger) As UInteger
    End Function
    <DllImport("credui.dll", EntryPoint:="CredUnPackAuthenticationBufferW", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function CredUnPackAuthenticationBuffer(flags As UInteger, input As IntPtr, inputSize As UInteger,
        userName As IntPtr, ByRef userChars As UInteger, domain As IntPtr, ByRef domainChars As UInteger,
        password As IntPtr, ByRef passwordChars As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("advapi32.dll", EntryPoint:="LogonUserW", CharSet:=CharSet.Unicode, ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function LogonUser(user As String, domain As String, password As IntPtr, logonType As Integer,
                                     provider As Integer, ByRef token As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function CloseHandle(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("advapi32.dll")>
    Private Shared Function LsaOpenPolicy(systemName As IntPtr, ByRef attributes As LsaObjectAttributes,
                                         access As UInteger, ByRef policy As IntPtr) As UInteger
    End Function
    <DllImport("advapi32.dll")>
    Private Shared Function LsaAddAccountRights(policy As IntPtr, <[In]> sid As Byte(),
                                               <[In]> rights As LsaUnicodeString(), count As UInteger) As UInteger
    End Function
    <DllImport("advapi32.dll")>
    Private Shared Function LsaNtStatusToWinError(status As UInteger) As UInteger
    End Function
    <DllImport("advapi32.dll")>
    Private Shared Function LsaClose(policy As IntPtr) As UInteger
    End Function

    Private Sub New()
    End Sub

    ''' <summary>SCHEDULED-OPERATIONS rule 31 (0.3): service logon uses the person's full account rights.
    ''' Both halves of a split token have the same user SID.</summary>
    Friend Shared Function MatchesPersonSid(actualSid As SecurityIdentifier, expectedSid As SecurityIdentifier) As Boolean
        Return ScheduledServiceArguments.IsPersonSid(actualSid) AndAlso actualSid.Equals(expectedSid)
    End Function

    ''' <summary>Prompt once, check the password and token SID, and use the credential only within this scope.</summary>
    Friend Shared Sub WithVerifiedPassword(account As String, sid As SecurityIdentifier, usePassword As Action(Of String, IntPtr))
        Dim input As IntPtr
        Dim output As IntPtr
        Dim inputSize As UInteger
        Dim outputSize As UInteger
        Try
            CredPackAuthenticationBuffer(0UI, account, "", IntPtr.Zero, inputSize)
            If inputSize = 0UI Then Throw New Win32Exception(Marshal.GetLastWin32Error(), "Could not prepare the Windows credential prompt.")
            Dim allocatedInput As UInteger = inputSize
            input = Marshal.AllocHGlobal(CInt(allocatedInput))
            Try
                If Not CredPackAuthenticationBuffer(0UI, account, "", input, inputSize) Then
                    Throw New Win32Exception(Marshal.GetLastWin32Error(), "Could not prepare the Windows credential prompt.")
                End If
                Dim info As New CredUiInfo With {.Size = Marshal.SizeOf(Of CredUiInfo)(),
                    .Caption = Localization.T("Служба операций по расписанию"),
                    .Message = Localization.TF("Введите пароль Windows для {0}.", Localization.LtrValue(account))}
                Dim package As UInteger
                Dim result As UInteger = CredUIPromptForWindowsCredentials(info, 0UI, package, input, inputSize,
                    output, outputSize, IntPtr.Zero, GenericCredentials)
                If result <> 0UI Then Throw New Win32Exception(CInt(result), "The Windows credential prompt did not complete.")
                UnpackAndVerify(output, outputSize, sid, usePassword)
            Finally
                ClearBuffer(input, allocatedInput)
            End Try
        Finally
            If input <> IntPtr.Zero Then Marshal.FreeHGlobal(input)
            If output <> IntPtr.Zero Then
                ClearBuffer(output, outputSize)
                Marshal.FreeCoTaskMem(output)
            End If
        End Try
    End Sub

    Private Shared Sub UnpackAndVerify(buffer As IntPtr, size As UInteger, expectedSid As SecurityIdentifier,
                                       usePassword As Action(Of String, IntPtr))
        Dim userChars, domainChars, passwordChars As UInteger
        CredUnPackAuthenticationBuffer(0UI, buffer, size, IntPtr.Zero, userChars, IntPtr.Zero, domainChars, IntPtr.Zero, passwordChars)
        If Marshal.GetLastWin32Error() <> CInt(InsufficientBuffer) OrElse userChars = 0UI OrElse passwordChars = 0UI Then
            Throw New Win32Exception(1326, "Windows did not return a password credential.")
        End If
        Dim userBytes As UInteger = userChars * 2UI
        Dim domainBytes As UInteger = Math.Max(1UI, domainChars) * 2UI
        Dim passwordBytes As UInteger = passwordChars * 2UI
        Dim user, domain, password, token As IntPtr
        Try
            user = Marshal.AllocHGlobal(CInt(userBytes))
            domain = Marshal.AllocHGlobal(CInt(domainBytes))
            password = Marshal.AllocHGlobal(CInt(passwordBytes))
            ClearBuffer(domain, domainBytes)
            domainChars = domainBytes \ 2UI
            If Not CredUnPackAuthenticationBuffer(0UI, buffer, size, user, userChars, domain, domainChars, password, passwordChars) Then
                Throw New Win32Exception(Marshal.GetLastWin32Error(), "Windows could not unpack the credential.")
            End If
            If Marshal.ReadInt16(password) = 0S Then Throw New Win32Exception(1326, "A Windows account password is required.")
            Dim userName As String = Marshal.PtrToStringUni(user)
            Dim realm As String = Marshal.PtrToStringUni(domain)
            Dim separator As Integer = userName.IndexOf("\"c)
            If separator >= 0 Then
                realm = userName.Substring(0, separator)
                userName = userName.Substring(separator + 1)
            End If
            If String.IsNullOrEmpty(realm) Then realm = If(userName.Contains("@"c), Nothing, ".")
            If Not LogonUser(userName, realm, password, InteractiveLogon, 0, token) Then
                Throw New Win32Exception(Marshal.GetLastWin32Error(), "Windows rejected the account password.")
            End If
            Using identity As New WindowsIdentity(token)
                If identity.IsSystem OrElse Not MatchesPersonSid(identity.User, expectedSid) Then
                    Throw New Win32Exception(1326, "The password must belong to the account that owns this list.")
                End If
                Dim serviceAccount As String = If(String.IsNullOrEmpty(realm), userName,
                    If(realm = ".", Environment.MachineName, realm) & "\" & userName)
                usePassword(serviceAccount, password)
            End Using
        Finally
            If token <> IntPtr.Zero Then CloseHandle(token)
            If password <> IntPtr.Zero Then
                ClearBuffer(password, passwordBytes)
                Marshal.FreeHGlobal(password)
            End If
            If domain <> IntPtr.Zero Then Marshal.FreeHGlobal(domain)
            If user <> IntPtr.Zero Then Marshal.FreeHGlobal(user)
        End Try
    End Sub

    Private Shared Sub ClearBuffer(buffer As IntPtr, bytes As UInteger)
        For i As Integer = 0 To CInt(bytes) - 1
            Marshal.WriteByte(buffer, i, 0)
        Next
    End Sub

    Friend Shared Sub GrantServiceLogon(sid As SecurityIdentifier)
        Dim attributes As New LsaObjectAttributes With {.Length = CUInt(Marshal.SizeOf(Of LsaObjectAttributes)())}
        Dim policy As IntPtr
        CheckLsa(LsaOpenPolicy(IntPtr.Zero, attributes, PolicyCreateAccount Or PolicyLookupNames, policy))
        Try
            Dim sidBytes(sid.BinaryLength - 1) As Byte
            sid.GetBinaryForm(sidBytes, 0)
            Dim rightName As IntPtr = Marshal.StringToHGlobalUni(ServiceLogonRight)
            Try
                Dim right As New LsaUnicodeString With {.Length = CUShort(ServiceLogonRight.Length * 2),
                    .MaximumLength = CUShort((ServiceLogonRight.Length + 1) * 2), .Buffer = rightName}
                CheckLsa(LsaAddAccountRights(policy, sidBytes, {right}, 1UI))
            Finally
                Marshal.FreeHGlobal(rightName)
            End Try
        Finally
            LsaClose(policy)
        End Try
    End Sub

    Private Shared Sub CheckLsa(status As UInteger)
        If status <> 0UI Then Throw New Win32Exception(CInt(LsaNtStatusToWinError(status)), "Could not grant the service logon right.")
    End Sub
End Class
