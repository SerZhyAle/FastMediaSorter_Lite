#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing

''' <summary>Palettes defined by WAVE-PARTICLES 0.16 rule 6 and section 3.3.</summary>
Friend Enum WaveParticlesPalette
    Dynamic = 0
    Green = 1
    Pink = 2
    Blue = 3
End Enum

''' <summary>Density/line-count profiles defined by WAVE-PARTICLES 0.16 rule 13 and section 3.2.</summary>
Friend Enum WaveParticlesProfile
    Full = 0
    Reduced = 1
End Enum

''' <summary>
''' One playback session of the "particles and lines" backdrop: the rolls of WAVE-PARTICLES section
''' 3.2 and the state and arithmetic of section 4 - and nothing else. No Graphics, no control, no
''' clock: the host hands in elapsed reference frames and draws what this class hands back, which is
''' what lets rules 2, 8, 9, 12 and 16 be proven in tests instead of by eye (ticket 029 F-1).
'''
''' Order of one frame, as the contract writes it: <see cref="Advance"/> (clock, ramp, particles, wash
''' alpha), then the host washes the buffer, strokes <see cref="LinePoints"/> lane by lane in
''' <see cref="LineColour"/>, and fills the first <see cref="VisibleParticleCount"/> items of
''' <see cref="Particles"/> in <see cref="ParticleColour"/>, presenting at <see cref="Intensity"/>.
''' </summary>
Friend NotInheritable Class WaveParticlesSession

    ''' <summary>One particle. Doubles throughout, like the reference implementation.</summary>
    Friend Structure Particle
        Public X As Double
        Public Y As Double
        Public Vx As Double
        Public Vy As Double
        Public Radius As Double
        Public Hue As Double
    End Structure

    Private ReadOnly random As Random
    Private ReadOnly particleSpread As Double
    Private _intensity As Double
    Private _speed As Double
    Private _density As Double

    ' --- rolled once per session (rule 3) ------------------------------------------------------
    Friend ReadOnly Palette As WaveParticlesPalette
    Friend ReadOnly Profile As WaveParticlesProfile
    Friend ReadOnly DirectionX As Double
    Friend ReadOnly DirectionY As Double
    Friend ReadOnly NormalX As Double
    Friend ReadOnly NormalY As Double
    Friend ReadOnly LineCount As Integer
    Friend ReadOnly StepPx As Double
    Friend ReadOnly StrokeWidth As Double
    Friend ReadOnly AmplitudeFraction As Double
    Friend ReadOnly SpeedMultiplier As Double
    Friend ReadOnly LineBaseHue As Double
    Friend ReadOnly LineHueStep As Double
    Friend ReadOnly ParticleHueBase As Double
    Friend ReadOnly Particles As Particle()

    ' --- running state (section 4) -------------------------------------------------------------
    ''' <summary>The phase t.</summary>
    Friend Property Phase As Double
    ''' <summary>f: reference frames drawn since the session started, capped at RAMP_FRAMES.</summary>
    Friend Property FramesDrawn As Double
    Friend Property Width As Integer
    Friend Property Height As Integer
    ''' <summary>Light surface (rule 7): moves the wash and the lightness of lines and particles,
    ''' never a hue.</summary>
    Friend Property Light As Boolean

    ''' <summary>Final present opacity, clamped to WAVE-PARTICLES section 3.5 [0, 1].</summary>
    Friend Property Intensity As Double
        Get
            Return _intensity
        End Get
        Set(value As Double)
            _intensity = ClampIntensity(value)
        End Set
    End Property

    ''' <summary>Phase clock multiplier, clamped to WAVE-PARTICLES section 3.5 [0.25, 2].</summary>
    Friend Property Speed As Double
        Get
            Return _speed
        End Get
        Set(value As Double)
            _speed = ClampSpeed(value)
        End Set
    End Property

    ''' <summary>Fraction of rolled particles drawn, clamped to WAVE-PARTICLES section 3.5 [0, 1].</summary>
    Friend Property Density As Double
        Get
            Return _density
        End Get
        Set(value As Double)
            _density = ClampDensity(value)
        End Set
    End Property

    ''' <summary>Number of particles visible under <see cref="Density"/> (rule 15): rounded and never
    ''' above the rolled count; 0 draws lines alone.</summary>
    Friend ReadOnly Property VisibleParticleCount As Integer
        Get
            Dim count As Integer = CInt(Math.Round(Particles.Length * _density, MidpointRounding.AwayFromZero))
            Return Math.Max(0, Math.Min(Particles.Length, count))
        End Get
    End Property

    Friend Sub New(random As Random, width As Integer, height As Integer, light As Boolean,
                   Optional palette As WaveParticlesPalette = WaveParticlesPalette.Dynamic,
                   Optional profile As WaveParticlesProfile = WaveParticlesProfile.Full,
                   Optional intensity As Double = WaveParticlesConstants.IntensityDefault,
                   Optional speed As Double = WaveParticlesConstants.SpeedDefault,
                   Optional density As Double = WaveParticlesConstants.DensityDefault)
        Me.random = If(random, New Random())
        Me.Width = Math.Max(0, width)
        Me.Height = Math.Max(0, height)
        Me.Light = light
        Me.Palette = If([Enum].IsDefined(GetType(WaveParticlesPalette), palette), palette, WaveParticlesPalette.Dynamic)
        Me.Profile = If([Enum].IsDefined(GetType(WaveParticlesProfile), profile), profile, WaveParticlesProfile.Full)
        _intensity = ClampIntensity(intensity)
        _speed = ClampSpeed(speed)
        _density = ClampDensity(density)

        Dim lineMin As Integer = If(Me.Profile = WaveParticlesProfile.Reduced, WaveParticlesConstants.ReducedLineCountMin, WaveParticlesConstants.LineCountMin)
        Dim lineMax As Integer = If(Me.Profile = WaveParticlesProfile.Reduced, WaveParticlesConstants.ReducedLineCountMax, WaveParticlesConstants.LineCountMax)
        Dim particleMin As Integer = If(Me.Profile = WaveParticlesProfile.Reduced, WaveParticlesConstants.ReducedParticleCountMin, WaveParticlesConstants.ParticleCountMin)
        Dim particleMax As Integer = If(Me.Profile = WaveParticlesProfile.Reduced, WaveParticlesConstants.ReducedParticleCountMax, WaveParticlesConstants.ParticleCountMax)

        Dim theta As Double = Uniform(0.0R, 360.0R) * Math.PI / 180.0R
        DirectionX = Math.Cos(theta) : DirectionY = Math.Sin(theta)
        NormalX = -Math.Sin(theta) : NormalY = Math.Cos(theta)
        LineCount = IntegerBetween(lineMin, lineMax)
        StepPx = WaveParticlesConstants.SampleStep * Uniform(WaveParticlesConstants.SampleStepJitterMin, WaveParticlesConstants.SampleStepJitterMax)
        StrokeWidth = Uniform(WaveParticlesConstants.StrokeWidthMin, WaveParticlesConstants.StrokeWidthMax)
        AmplitudeFraction = Uniform(WaveParticlesConstants.AmplitudeFractionMin, WaveParticlesConstants.AmplitudeFractionMax)
        Dim particleCount As Integer = IntegerBetween(particleMin, particleMax)
        SpeedMultiplier = Uniform(WaveParticlesConstants.SpeedMultiplierMin, WaveParticlesConstants.SpeedMultiplierMax)

        ' Palettes (WAVE-PARTICLES section 3.3).
        Select Case Me.Palette
            Case WaveParticlesPalette.Green
                LineBaseHue = Uniform(WaveParticlesConstants.GreenLineHueMin, WaveParticlesConstants.GreenLineHueMax)
                LineHueStep = Uniform(WaveParticlesConstants.BandedLineHueStepMin, WaveParticlesConstants.BandedLineHueStepMax)
                ParticleHueBase = WaveParticlesConstants.GreenParticleHueCentre + (Uniform(0.0R, 1.0R) - 0.5R) * WaveParticlesConstants.BandedParticleSpread
                particleSpread = WaveParticlesConstants.BandedParticleSpread
            Case WaveParticlesPalette.Pink
                LineBaseHue = Uniform(WaveParticlesConstants.PinkLineHueMin, WaveParticlesConstants.PinkLineHueMax)
                LineHueStep = Uniform(WaveParticlesConstants.BandedLineHueStepMin, WaveParticlesConstants.BandedLineHueStepMax)
                ParticleHueBase = WaveParticlesConstants.PinkParticleHueCentre + (Uniform(0.0R, 1.0R) - 0.5R) * WaveParticlesConstants.BandedParticleSpread
                particleSpread = WaveParticlesConstants.BandedParticleSpread
            Case WaveParticlesPalette.Blue
                LineBaseHue = Uniform(WaveParticlesConstants.BlueLineHueMin, WaveParticlesConstants.BlueLineHueMax)
                LineHueStep = Uniform(WaveParticlesConstants.BandedLineHueStepMin, WaveParticlesConstants.BandedLineHueStepMax)
                ParticleHueBase = WaveParticlesConstants.BlueParticleHueCentre + (Uniform(0.0R, 1.0R) - 0.5R) * WaveParticlesConstants.BandedParticleSpread
                particleSpread = WaveParticlesConstants.BandedParticleSpread
            Case Else
                LineBaseHue = Uniform(0.0R, 360.0R)
                LineHueStep = Uniform(WaveParticlesConstants.LineHueStepMin, WaveParticlesConstants.LineHueStepMax)
                ParticleHueBase = Uniform(0.0R, 360.0R)
                particleSpread = WaveParticlesConstants.DynamicParticleSpread
        End Select

        Particles = New Particle(particleCount - 1) {}
        For i As Integer = 0 To particleCount - 1
            Particles(i) = RollParticle()
        Next
        SeedPositions()
    End Sub

    Private Function RollParticle() As Particle
        Dim along As Double = (WaveParticlesConstants.ParticleSpeedBase + Uniform(0.0R, WaveParticlesConstants.ParticleSpeedRange)) * SpeedMultiplier
        If Uniform(0.0R, 1.0R) < WaveParticlesConstants.CounterDriftProbability Then along *= WaveParticlesConstants.CounterDriftFactor
        Dim jitterX As Double = (Uniform(0.0R, 1.0R) - 0.5R) * WaveParticlesConstants.ParticleJitter * SpeedMultiplier
        Dim jitterY As Double = (Uniform(0.0R, 1.0R) - 0.5R) * WaveParticlesConstants.ParticleJitter * SpeedMultiplier
        Return New Particle With {
            .Radius = Uniform(WaveParticlesConstants.ParticleRadiusMin, WaveParticlesConstants.ParticleRadiusMax),
            .Vx = DirectionX * along + jitterX,
            .Vy = DirectionY * along + jitterY,
            .Hue = HueOf(ParticleHueBase + (Uniform(0.0R, 1.0R) - 0.5R) * particleSpread)}
    End Function

    Private Sub SeedPositions()
        For i As Integer = 0 To Particles.Length - 1
            Particles(i).X = Uniform(0.0R, Width)
            Particles(i).Y = Uniform(0.0R, Height)
        Next
    End Sub

    Private Function Uniform(low As Double, high As Double) As Double
        Return low + random.NextDouble() * (high - low)
    End Function

    Private Function IntegerBetween(low As Integer, high As Integer) As Integer
        Return low + CInt(Math.Floor(random.NextDouble() * (high - low + 1)))
    End Function

    Friend Shared Function HueOf(value As Double) As Double
        Return ((value Mod 360.0R) + 360.0R) Mod 360.0R
    End Function

    Friend Shared Function ClampIntensity(value As Double) As Double
        Return ClampTuning(value, WaveParticlesConstants.IntensityMin, WaveParticlesConstants.IntensityMax, WaveParticlesConstants.IntensityDefault)
    End Function

    Friend Shared Function ClampSpeed(value As Double) As Double
        Return ClampTuning(value, WaveParticlesConstants.SpeedMin, WaveParticlesConstants.SpeedMax, WaveParticlesConstants.SpeedDefault)
    End Function

    Friend Shared Function ClampDensity(value As Double) As Double
        Return ClampTuning(value, WaveParticlesConstants.DensityMin, WaveParticlesConstants.DensityMax, WaveParticlesConstants.DensityDefault)
    End Function

    Private Shared Function ClampTuning(value As Double, low As Double, high As Double, fallback As Double) As Double
        If Double.IsNaN(value) OrElse Double.IsInfinity(value) Then Return fallback
        Return Math.Max(low, Math.Min(high, value))
    End Function

    Friend Shared Function PaletteKey(palette As WaveParticlesPalette) As String
        Select Case palette
            Case WaveParticlesPalette.Green : Return WaveParticlesConstants.PaletteGreen
            Case WaveParticlesPalette.Pink : Return WaveParticlesConstants.PalettePink
            Case WaveParticlesPalette.Blue : Return WaveParticlesConstants.PaletteBlue
            Case Else : Return WaveParticlesConstants.PaletteDynamic
        End Select
    End Function

    Friend Shared Function ParsePalette(key As String) As WaveParticlesPalette
        If String.IsNullOrWhiteSpace(key) Then Return WaveParticlesPalette.Dynamic
        Select Case key.Trim().ToUpperInvariant()
            Case WaveParticlesConstants.PaletteGreen : Return WaveParticlesPalette.Green
            Case WaveParticlesConstants.PalettePink : Return WaveParticlesPalette.Pink
            Case WaveParticlesConstants.PaletteBlue : Return WaveParticlesPalette.Blue
            Case Else : Return WaveParticlesPalette.Dynamic
        End Select
    End Function

    Friend Shared Function ProfileKey(profile As WaveParticlesProfile) As String
        Return If(profile = WaveParticlesProfile.Reduced, "REDUCED", "FULL")
    End Function

    Friend Shared Function ParseProfile(key As String) As WaveParticlesProfile
        If String.Equals(If(key, String.Empty).Trim(), "REDUCED", StringComparison.OrdinalIgnoreCase) Then
            Return WaveParticlesProfile.Reduced
        End If
        Return WaveParticlesProfile.Full
    End Function

    ' --- section 4 -----------------------------------------------------------------------------

    ''' <summary>The ramp gain g for the frames drawn so far (rule 8): 0.35 rising to 1.</summary>
    Friend ReadOnly Property Gain As Double
        Get
            Dim p As Double = FramesDrawn / WaveParticlesConstants.RampFrames
            Return WaveParticlesConstants.RampGainStart + (1.0R - WaveParticlesConstants.RampGainStart) * p * (2.0R - p)
        End Get
    End Property

    ''' <summary>Opacity of every line this frame, rule 16 included.</summary>
    Friend ReadOnly Property LineOpacity As Double
        Get
            Return (WaveParticlesConstants.LineOpacityBase + WaveParticlesConstants.LineOpacityGain * Gain) * WaveParticlesConstants.OpacityScale
        End Get
    End Property

    Friend ReadOnly Property ParticleOpacity As Double
        Get
            Return (WaveParticlesConstants.ParticleOpacityBase + WaveParticlesConstants.ParticleOpacityGain * Gain) * WaveParticlesConstants.OpacityScale
        End Get
    End Property

    ''' <summary>The colour the buffer is washed with, and the one a fresh or still frame starts from.</summary>
    Friend ReadOnly Property WashColour As Color
        Get
            Dim c As Integer = If(Light, WaveParticlesConstants.WashLightChannel, WaveParticlesConstants.WashDarkChannel)
            Return Color.FromArgb(c, c, c)
        End Get
    End Property

    ''' <summary>
    ''' One frame covering <paramref name="referenceFrames"/> reference frames (k): advances the clock,
    ''' the ramp and every particle (rule 2), and returns the wash alpha 1 - (1 - WASH_ALPHA)^k that
    ''' leaves what k washes at WASH_ALPHA would leave (section 4 as amended in 0.10). A step is clamped
    ''' to <see cref="WaveParticlesConstants.MaxFramesPerTick"/>, so a stall is not replayed.
    ''' </summary>
    Friend Function Advance(referenceFrames As Double) As Double
        Dim k As Double = ClampFrames(referenceFrames)
        ' Section 4 and 5 (0.15): speed scales the phase clock only; particles advance by k alone.
        Phase += WaveParticlesConstants.TimeStep * _speed * k
        FramesDrawn = Math.Min(FramesDrawn + k, CDbl(WaveParticlesConstants.RampFrames))
        Dim w As Double = Width
        Dim h As Double = Height
        For i As Integer = 0 To Particles.Length - 1
            Dim p As Particle = Particles(i)
            p.X += p.Vx * k
            p.Y += p.Vy * k
            ' Section 4 as amended in 0.12: an overshoot is mirrored back across the edge crossed and
            ' the velocity turned inward, so after every step the particle is inside the buffer whatever
            ' k was - a flip while still outside could oscillate beyond the edge for minutes.
            If p.X < 0 Then p.X = Math.Min(-p.X, w) : p.Vx = Math.Abs(p.Vx)
            If p.X > w Then p.X = Math.Max(2.0R * w - p.X, 0.0R) : p.Vx = -Math.Abs(p.Vx)
            If p.Y < 0 Then p.Y = Math.Min(-p.Y, h) : p.Vy = Math.Abs(p.Vy)
            If p.Y > h Then p.Y = Math.Max(2.0R * h - p.Y, 0.0R) : p.Vy = -Math.Abs(p.Vy)
            Particles(i) = p
        Next
        Return 1.0R - Math.Pow(1.0R - WaveParticlesConstants.WashAlpha, k)
    End Function

    Friend Shared Function ClampFrames(referenceFrames As Double) As Double
        If Double.IsNaN(referenceFrames) OrElse referenceFrames < 0.0R Then Return 0.0R
        Return Math.Min(referenceFrames, WaveParticlesConstants.MaxFramesPerTick)
    End Function

    ''' <summary>Reference frames in an elapsed span, the unit the whole contract counts in.</summary>
    Friend Shared Function FramesIn(elapsedSeconds As Double) As Double
        Return elapsedSeconds / WaveParticlesConstants.ReferenceFrameSeconds
    End Function

    ''' <summary>The points of lane <paramref name="lane"/> along the session's direction, in buffer
    ''' pixels: sampled every <see cref="StepPx"/> across the path span, centred on the drifting centre.</summary>
    Friend Function LinePoints(lane As Integer) As PointF()
        Dim w As Double = Width
        Dim h As Double = Height
        Dim small As Double = Math.Min(w, h)
        Dim drift As Double = Math.Sin(WaveParticlesConstants.CentreDriftRate * Phase) * WaveParticlesConstants.CentreDriftFraction * small
        Dim cx As Double = w / 2.0R + DirectionX * drift
        Dim cy As Double = h / 2.0R + DirectionY * drift
        Dim laneSpacing As Double = WaveParticlesConstants.LaneFraction * small
        Dim span As Double = Math.Sqrt(w * w + h * h) + WaveParticlesConstants.SpanExtraSteps * StepPx
        Dim band As Double = (lane - (LineCount - 1) / 2.0R) * laneSpacing
        Dim envelope As Double = WaveParticlesConstants.EnvelopeBase + WaveParticlesConstants.EnvelopeGain *
            Math.Abs(Math.Sin(WaveParticlesConstants.EnvelopeRate * Phase + WaveParticlesConstants.EnvelopeLaneStep * lane))
        Dim amplitude As Double = h * AmplitudeFraction * Gain * envelope

        Dim points As New List(Of PointF)()
        Dim s As Double = -span / 2.0R
        While s <= span / 2.0R
            Dim offset As Double = band + Math.Sin(WaveParticlesConstants.SpatialFrequency * s + Phase + WaveParticlesConstants.LanePhaseStep * lane) * amplitude
            points.Add(New PointF(CSng(cx + DirectionX * s + NormalX * offset), CSng(cy + DirectionY * s + NormalY * offset)))
            s += StepPx
        End While
        Return points.ToArray()
    End Function

    Friend Function LineColour(lane As Integer) As Color
        Return HslColour(HueOf(LineBaseHue + lane * LineHueStep), WaveParticlesConstants.LineSaturation,
                         If(Light, WaveParticlesConstants.LineLightnessLight, WaveParticlesConstants.LineLightnessDark), LineOpacity)
    End Function

    Friend Function ParticleColour(index As Integer) As Color
        Return HslColour(Particles(index).Hue, WaveParticlesConstants.ParticleSaturation,
                         If(Light, WaveParticlesConstants.ParticleLightnessLight, WaveParticlesConstants.ParticleLightnessDark), ParticleOpacity)
    End Function

    ' --- rules 9 and 12 --------------------------------------------------------------------------

    ''' <summary>
    ''' Rule 12: a size change keeps every roll and the ramp counter; only the particle positions are
    ''' re-seeded inside the new bounds. (The host carries the old buffer, stretched, into the new one.)
    ''' </summary>
    Friend Sub Resize(width As Integer, height As Integer)
        Me.Width = Math.Max(0, width)
        Me.Height = Math.Max(0, height)
        SeedPositions()
    End Sub

    ''' <summary>
    ''' Rule 9: the frame the animation would have reached after RAMP_FRAMES frames. The session goes
    ''' back to the start, its particles are re-seeded, and exactly RAMP_FRAMES passes of k = 1 run;
    ''' <paramref name="drawPass"/> is called after each with that pass's wash alpha, and the host draws
    ''' into a buffer it has already filled with <see cref="WashColour"/> at full opacity.
    ''' </summary>
    Friend Sub SettledFrame(drawPass As Action(Of Double))
        Phase = 0.0R
        FramesDrawn = 0.0R
        SeedPositions()
        For i As Integer = 1 To WaveParticlesConstants.RampFrames
            Dim washAlpha As Double = Advance(1.0R)
            If drawPass IsNot Nothing Then drawPass(washAlpha)
        Next
    End Sub

    ''' <summary>HSL (degrees, 0..1, 0..1) with an opacity in 0..1 - the one conversion every surface of
    ''' the contract uses.</summary>
    Friend Shared Function HslColour(hue As Double, saturation As Double, lightness As Double, alpha As Double) As Color
        Dim c As Double = (1.0R - Math.Abs(2.0R * lightness - 1.0R)) * saturation
        Dim x As Double = c * (1.0R - Math.Abs((hue / 60.0R) Mod 2.0R - 1.0R))
        Dim m As Double = lightness - c / 2.0R
        Dim r As Double = m, green As Double = m, blue As Double = m
        If hue < 60 Then
            r = c + m : green = x + m
        ElseIf hue < 120 Then
            r = x + m : green = c + m
        ElseIf hue < 180 Then
            green = c + m : blue = x + m
        ElseIf hue < 240 Then
            green = x + m : blue = c + m
        ElseIf hue < 300 Then
            r = x + m : blue = c + m
        Else
            r = c + m : blue = x + m
        End If
        Return Color.FromArgb(Channel(alpha), Channel(r), Channel(green), Channel(blue))
    End Function

    Private Shared Function Channel(value As Double) As Integer
        Return Math.Max(0, Math.Min(255, CInt(Math.Round(value * 255.0R))))
    End Function
End Class
#End If
