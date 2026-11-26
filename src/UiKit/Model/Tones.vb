Namespace Model

    Public Enum Tone
        Neutral = 0
        Ok = 1
        Info = 2
        Warning = 3
        Danger = 4
    End Enum

    Public Enum PartState
        Ready = 0        ' present, on, working
        Absent = 1       ' not in this install or package: nothing is drawn, no hint, no door
        Off = 2          ' present, switched off by the person
        Broken = 3       ' present, on, not working now
        Restricted = 4   ' forbidden by the package or the edition
    End Enum

End Namespace
