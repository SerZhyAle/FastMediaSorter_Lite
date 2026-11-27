Option Strict On

''' <summary>The password of an outsider link, made here and nowhere else (structure/sm-account.md 10.1, N-8).
'''
''' Moved out of Folder_Outside_Access_Form.OnGeneratePasswordClicked (ticket FMSWIN-0402, part 13-B1), the body unchanged: 12 random bytes
''' from the system generator, Base64, "+" becomes "x", "/" becomes "y", the trailing "=" is removed, so the text is 16 characters of
''' [A-Za-z0-9xy]. The caller decides where the text goes (the window's box today, the one-time password dialog of the new page later); this
''' class keeps and logs nothing.
''' A plain class: no System.Windows.Forms and no System.Windows type.</summary>
Friend NotInheritable Class LinkPasswordGenerator

    Private Sub New()
    End Sub

    ''' <summary>A new random link password. The gate of outward access is the caller's to ask before this is called.</summary>
    Friend Shared Function Generate() As String
        Dim bytes As Byte() = New Byte(11) {}
        System.Security.Cryptography.RandomNumberGenerator.Fill(bytes)
        Return Convert.ToBase64String(bytes).Replace("+"c, "x"c).Replace("/"c, "y"c).TrimEnd("="c)
    End Function

End Class
