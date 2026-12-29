DEFINT A-Z

'//** Define user variables for our starfield...
    TYPE Universe
        x       AS INTEGER
        y       AS INTEGER
        z       AS SINGLE
    END TYPE

DECLARE SUB Check.Blue ()
DECLARE SUB Check.Chrome ()
DECLARE SUB Check.Cyan ()
DECLARE SUB Check.Green ()
DECLARE SUB Check.Orange ()
DECLARE SUB Check.Purple ()
DECLARE SUB Check.Red ()
DECLARE SUB Check.White ()
DECLARE SUB End.Screen ()
DECLARE SUB Fade.Out ()
DECLARE SUB Init.Message ()
DECLARE SUB Marbles (w.X, w.Y, r.X, r.Y, g.X, g.Y, b.X, b.Y, c.X, c.Y, cy.X, cy.Y, p.X, p.Y, o.X, o.Y)
DECLARE SUB Scroll.Print (Letter$, Left.X, Right.X, Text.Y)

DECLARE FUNCTION Get.Key ()
   
    CONST fEpi = 74                                     ' Elements per image
                                                        ' for our scrolly...

    CONST bEpi = 62                                     ' Elements per image
                                                        ' for our marbles...
   
    CONST Marble.Radius = 7                             ' For our collision
                                                        ' detection

    CONST Max.Stars = 500                               ' For our starfield...

    CONST White = 0, Red = 1, Green = 2                 ' Just some offset
    CONST Blue = 3, Chrome = 4, Purple = 5              ' numbers to our
    CONST Cyan = 6, Orange = 7                          ' marble images

    COMMON SHARED Char.Line, Char.Width, Msg$           ' For our scrolly...
   
    COMMON SHARED Center.X, Center.Y, Direction, Speed! ' For our starfield...
                                    
    COMMON SHARED Add.White.X, Add.White.Y              ' These are for our
    COMMON SHARED Add.Red.X, Add.Red.Y                  ' hit detection
    COMMON SHARED Add.Green.X, Add.Green.Y              ' routines... Also
    COMMON SHARED Add.Blue.X, Add.Blue.Y                ' used for general
    COMMON SHARED Add.Chrome.X, Add.Chrome.Y            ' marble movement...
    COMMON SHARED Add.Cyan.X, Add.Cyan.Y
    COMMON SHARED Add.Purple.X, Add.Purple.Y
    COMMON SHARED Add.Orange.X, Add.Orange.Y
   
    COMMON SHARED White.Center.X, White.Center.Y        ' So are these...
    COMMON SHARED Red.Center.X, Red.Center.Y
    COMMON SHARED Green.Center.X, Green.Center.Y
    COMMON SHARED Blue.Center.X, Blue.Center.Y
    COMMON SHARED Chrome.Center.X, Chrome.Center.Y
    COMMON SHARED Cyan.Center.X, Cyan.Center.Y
    COMMON SHARED Purple.Center.X, Purple.Center.Y
    COMMON SHARED Orange.Center.X, Orange.Center.Y
   
    DIM SHARED Star(0 TO Max.Stars) AS Universe         ' For our starfield...

    '//** ---------------------------------------------------------- **\\
    '||** Here we are just DIMensioning our graphics arrays, and     **||
    '||** capturing the images into the arrays from their respective **||
    '||** files...                                                   **||
    '\\** ---------------------------------------------------------- **//
    Size& = (999 - 7) \ 2                               ' Our Marble
    DIM SHARED Marble(Size&)                            ' graphics images...
    DEF SEG = VARSEG(Marble(0))
        BLOAD "C:\Matt\QB\Projects\Marbles\Marbles.PIC", 0
    DEF SEG

    Size& = (7407 - 7) \ 2                              ' And our Font
    DIM SHARED Font(Size&)                              ' graphics images...
    DEF SEG = VARSEG(Font(0))
        BLOAD "C:\Matt\QB\Projects\Marbles\Marbles.FNT", 0
    DEF SEG

    SCREEN 13                                           ' 320x200x256...

    RANDOMIZE TIMER                                     ' I wonder what this
                                                        ' does¿

'//** ------------------------------------------------------------------------
'||** Here is where we initialize all of our separate marbles' properties...
'\\** ------------------------------------------------------------------------
   
    '//** ---------------- **\\
    '||** the WHITE marble **||
    '\\** ---------------- **//
    w.X = RND * 308                                     ' Our current marble's
    w.Y = RND * 177                                     ' starting X and Y
    White.Center.X = w.X + 5
    White.Center.Y = w.Y + 4
    DO                                                  ' How fast is it gonna
        Add.White.X = RND * 12 - 6                      ' bounce¿ And in which
        Add.White.Y = RND * 12 - 6                      ' direction¿ This code
    LOOP UNTIL Add.White.X <> 0 AND Add.White.Y <> 0    ' is the same for the
                                                        ' rest of the marbles,
                                                        ' so don't expect any
                                                        ' more comments for
                                                        ' identical code...
    '//** -------------- **\\
    '||** the RED marble **||
    '\\** -------------- **//
    r.X = RND * 308
    r.Y = RND * 177
    Red.Center.X = r.X + 5
    Red.Center.Y = r.Y + 4
    DO
        Add.Red.X = RND * 12 - 6
        Add.Red.Y = RND * 12 - 6
    LOOP UNTIL Add.Red.X <> 0 AND Add.Red.Y <> 0

    '//** ---------------- **\\
    '||** the GREEN marble **||
    '\\** ---------------- **//
    g.X = RND * 308
    g.Y = RND * 177
    Green.Center.X = g.X + 5
    Green.Center.Y = g.Y + 4
    DO
        Add.Green.X = RND * 12 - 6
        Add.Green.Y = RND * 12 - 6
    LOOP UNTIL Add.Green.X <> 0 AND Add.Green.Y <> 0
   
    '//** --------------- **\\
    '||** the BLUE marble **||
    '\\** --------------- **//
    b.X = RND * 308
    b.Y = RND * 177
    Blue.Center.X = b.X + 5
    Blue.Center.Y = b.Y + 4
    DO
        Add.Blue.X = RND * 12 - 6
        Add.Blue.Y = RND * 12 - 6
    LOOP UNTIL Add.Blue.X <> 0 AND Add.Blue.Y <> 0

    '//** ----------------- **\\
    '||** the CHROME marble **||
    '\\** ----------------- **//
    c.X = RND * 308
    c.Y = RND * 177
    Chrome.Center.X = c.X + 5
    Chrome.Center.Y = c.Y + 4
    DO
        Add.Chrome.X = RND * 12 - 6
        Add.Chrome.Y = RND * 12 - 6
    LOOP UNTIL Add.Chrome.X <> 0 AND Add.Chrome.Y <> 0

    '//** --------------- **\\
    '||** the CYAN marble **||
    '\\** --------------- **//
    cy.X = RND * 308
    cy.Y = RND * 177
    Cyan.Center.X = cy.X + 5
    Cyan.Center.Y = cy.Y + 4
    DO
        Add.Cyan.X = RND * 12 - 6
        Add.Cyan.Y = RND * 12 - 6
    LOOP UNTIL Add.Cyan.X <> 0 AND Add.Cyan.Y <> 0

    '//** ----------------- **\\
    '||** the Purple marble **||
    '\\** ----------------- **//
    p.X = RND * 308
    p.Y = RND * 177
    Purple.Center.X = p.X + 5
    Purple.Center.Y = p.Y + 4
    DO
        Add.Purple.X = RND * 12 - 6
        Add.Purple.Y = RND * 12 - 6
    LOOP UNTIL Add.Purple.X <> 0 AND Add.Purple.Y <> 0

    '//** --------------------- **\\
    '||** and the ORANGE marble **||
    '\\** --------------------- **//
    o.X = RND * 308
    o.Y = RND * 177
    Orange.Center.X = o.X + 5
    Orange.Center.Y = o.Y + 4
    DO
        Add.Orange.X = RND * 12 - 6
        Add.Orange.Y = RND * 12 - 6
    LOOP UNTIL Add.Orange.X <> 0 AND Add.Orange.Y <> 0

'//** ------------------------------------------------------------------------
'||** End of marble initialization...
'\\** ------------------------------------------------------------------------

'//** Now we initialize our starfield values...

    FOR t = 0 TO Max.Stars
        Star(t).x = RND * 16384 - 8192
        Star(t).y = RND * 8192 - 4096
        Star(t).z = RND * 62 + 1
    NEXT
      
    Center.X = 159
    Center.Y = 99
    Direction = 1                                       ' Keep track of stars
                                                        ' direction...
    Speed! = .5                                         ' and speed...

    Init.Message                                        ' Get the entire
                                                        ' message of our
                                                        ' scrolly...
  
    Text.Length = 1                                     ' Initialize the
                                                        ' length of our
                                                        ' scrolly...
  
    Max.Text.Length = LEN(Msg$) + 1                     ' And grab the
                                                        ' total length
                                                        ' of our scrolly...

'//** ------------------------------------------------------------------------
'||** This is the beginning of our main program loop...
'\\** ------------------------------------------------------------------------

DO

    WAIT &H3DA, 8                                       ' A tiny delay for a
                                                        ' smooth frame rate...

    Marbles w.X, w.Y, r.X, r.Y, g.X, g.Y, b.X, b.Y, c.X, c.Y, cy.X, cy.Y, p.X, p.Y, o.X, o.Y
   
    Letter$ = UCASE$(MID$(Msg$, Text.Length, 1))        ' Which letter are we
                                                        ' going to scroll in
                                                        ' our scrolly?

    Scroll.Print Letter$, 0, 319, 187                   ' Got it? Scroll it!

    Char.Line = Char.Line + 1                           ' Increase character
                                                        ' width counter...

    IF Char.Line = Char.Width + 1 THEN                  ' If it's max, then
        Char.Line = 0                                   ' we're done scrolling
        Text.Length = Text.Length + 1                   ' scrolling the
        IF Text.Length = Max.Text.Length THEN           ' letter... Re-init
            Text.Length = 1                             ' and grab the next
        END IF                                          ' letter in the
    END IF                                              ' message...

    SELECT CASE Get.Key
        CASE 78, 13
            IF Speed! < 2 THEN
                IF Speed! >= 0 THEN
                    Direction = 1
                END IF
                Speed! = Speed! + .01
            ELSE
                Speed! = 2
            END IF
        CASE 74, 12
            IF Speed! > -2 THEN
                IF Speed! < 0 THEN
                    Direction = 0
                END IF
                Speed! = Speed! - .01
            ELSE
                Speed! = -2
            END IF
        CASE 75
            IF Center.X > 0 THEN
                Center.X = Center.X - 1
            ELSE
                Center.X = 0
            END IF
        CASE 77
            IF Center.X < 319 THEN
                Center.X = Center.X + 1
            ELSE
                Center.X = 319
            END IF
        CASE 72
            IF Center.Y < 199 THEN
                Center.Y = Center.Y + 1
            ELSE
                Center.Y = 199
            END IF
        CASE 80
            IF Center.Y > 0 THEN
                Center.Y = Center.Y - 1
            ELSE
                Center.Y = 0
            END IF
        CASE 76
            Center.X = 159
            Center.Y = 99
    END SELECT

    IF Get.Key <> 42 THEN                               ' If the user is NOT
                                                        ' holding down the
                                                        ' left shit key, then
                                                        ' the program is not
                                                        ' paused, so update
                                                        ' everything below...
        '//** ---------------- **\\
        '||** the WHITE marble **||
        '\\** ---------------- **//
        w.X = w.X + Add.White.X
        w.Y = w.Y + Add.White.Y
        White.Center.X = w.X + 5
        White.Center.Y = w.Y + 4
        IF w.X + Add.White.X < 0 OR w.X + Add.White.X > 308 THEN      ' -24x, 332
            Add.White.X = -Add.White.X
        END IF
        IF w.Y + Add.White.Y < 0 OR w.Y + Add.White.Y > 176 THEN     ' -22y, 199
            Add.White.Y = -Add.White.Y
        END IF

        '//** -------------- **\\
        '||** the RED marble **||
        '\\** -------------- **//
        r.X = r.X + Add.Red.X
        r.Y = r.Y + Add.Red.Y
        Red.Center.X = r.X + 5
        Red.Center.Y = r.Y + 4
        IF r.X + Add.Red.X < 0 OR r.X + Add.Red.X > 308 THEN
            Add.Red.X = -Add.Red.X
        END IF
        IF r.Y + Add.Red.Y < 0 OR r.Y + Add.Red.Y > 176 THEN
            Add.Red.Y = -Add.Red.Y
        END IF
   
        '//** ---------------- **\\
        '||** the GREEN marble **||
        '\\** ---------------- **//
        g.X = g.X + Add.Green.X
        g.Y = g.Y + Add.Green.Y
        Green.Center.X = g.X + 5
        Green.Center.Y = g.Y + 4
        IF g.X + Add.Green.X < 0 OR g.X + Add.Green.X > 308 THEN
            Add.Green.X = -Add.Green.X
        END IF
        IF g.Y + Add.Green.Y < 0 OR g.Y + Add.Green.Y > 176 THEN
            Add.Green.Y = -Add.Green.Y
        END IF
   
        '//** --------------- **\\
        '||** the BLUE marble **||
        '\\** --------------- **//
        b.X = b.X + Add.Blue.X
        b.Y = b.Y + Add.Blue.Y
        Blue.Center.X = b.X + 5
        Blue.Center.Y = b.Y + 4
        IF b.X + Add.Blue.X < 0 OR b.X + Add.Blue.X > 308 THEN
            Add.Blue.X = -Add.Blue.X
        END IF
        IF b.Y + Add.Blue.Y < 0 OR b.Y + Add.Blue.Y > 176 THEN
            Add.Blue.Y = -Add.Blue.Y
        END IF
   
        '//** ----------------- **\\
        '||** the CHROME marble **||
        '\\** ----------------- **//
        c.X = c.X + Add.Chrome.X
        c.Y = c.Y + Add.Chrome.Y
        Chrome.Center.X = c.X + 5
        Chrome.Center.Y = c.Y + 4
        IF c.X + Add.Chrome.X < 0 OR c.X + Add.Chrome.X > 308 THEN
            Add.Chrome.X = -Add.Chrome.X
        END IF
        IF c.Y + Add.Chrome.Y < 0 OR c.Y + Add.Chrome.Y > 176 THEN
            Add.Chrome.Y = -Add.Chrome.Y
        END IF

        '//** --------------- **\\
        '||** the CYAN marble **||
        '\\** --------------- **//
        cy.X = cy.X + Add.Cyan.X
        cy.Y = cy.Y + Add.Cyan.Y
        Cyan.Center.X = cy.X + 5
        Cyan.Center.Y = cy.Y + 4
        IF cy.X + Add.Cyan.X < 0 OR cy.X + Add.Cyan.X > 308 THEN
            Add.Cyan.X = -Add.Cyan.X
        END IF
        IF cy.Y + Add.Cyan.Y < 0 OR cy.Y + Add.Cyan.Y > 176 THEN
            Add.Cyan.Y = -Add.Cyan.Y
        END IF
   
        '//** ----------------- **\\
        '||** the PURPLE marble **||
        '\\** ----------------- **//
        p.X = p.X + Add.Purple.X
        p.Y = p.Y + Add.Purple.Y
        Purple.Center.X = p.X + 5
        Purple.Center.Y = p.Y + 4
        IF p.X + Add.Purple.X < 0 OR p.X + Add.Purple.X > 308 THEN
            Add.Purple.X = -Add.Purple.X
        END IF
        IF p.Y + Add.Purple.Y < 0 OR p.Y + Add.Purple.Y > 176 THEN
            Add.Purple.Y = -Add.Purple.Y
        END IF
   
    END IF                                              ' End of left shift
                                                        ' check...

    '//** --------------------- **\\
    '||** and the ORANGE marble **||
    '\\** --------------------- **//
    o.X = o.X + Add.Orange.X
    o.Y = o.Y + Add.Orange.Y
    Orange.Center.X = o.X + 5
    Orange.Center.Y = o.Y + 4
    IF o.X + Add.Orange.X < 0 OR o.X + Add.Orange.X > 308 THEN
        Add.Orange.X = -Add.Orange.X
    END IF
    IF o.Y + Add.Orange.Y < 0 OR o.Y + Add.Orange.Y > 176 THEN
        Add.Orange.Y = -Add.Orange.Y
    END IF

    Check.White                                         ' Hit detection
    Check.Red                                           ' routines that check
    Check.Green                                         ' every marble against
    Check.Blue                                          ' every other marble
    Check.Chrome                                        ' on the screen...
    Check.Cyan
    Check.Purple
    Check.Orange

LOOP UNTIL Get.Key = 1                                  ' Do all this shit
                                                        ' until the user
                                                        ' presses ESC...
                                                       
ERASE Marble                                            ' Free up the memory
                                                        ' that contained all
                                                        ' this image data...

Fade.Out                                                ' Fade out our pretty
                                                        ' program...

End.Screen                                              ' Hmmm...¿

SYSTEM                                                  ' We don't have
                                                        ' control any more.
                                                        ' :-(

SUB Check.Blue

    b.wx.d = ABS(Blue.Center.X - White.Center.X)       ' Blue to
    b.wy.d = ABS(Blue.Center.Y - White.Center.Y)       '         White
    b.rx.d = ABS(Blue.Center.X - Red.Center.X)         ' Blue to
    b.ry.d = ABS(Blue.Center.Y - Red.Center.Y)         '         Red
    b.gx.d = ABS(Blue.Center.X - Green.Center.X)       ' Blue to
    b.gy.d = ABS(Blue.Center.Y - Green.Center.Y)       '         Green
    b.cx.d = ABS(Blue.Center.X - Chrome.Center.X)      ' Blue to
    b.cy.d = ABS(Blue.Center.Y - Chrome.Center.Y)      '         Chrome
    b.cyx.d = ABS(Blue.Center.X - Cyan.Center.X)       ' Blue to
    b.cyy.d = ABS(Blue.Center.Y - Cyan.Center.Y)       '         Cyan
    b.px.d = ABS(Blue.Center.X - Purple.Center.X)      ' Blue to
    b.py.d = ABS(Blue.Center.Y - Purple.Center.Y)      '         Purple
    b.ox.d = ABS(Blue.Center.X - Orange.Center.X)      ' Blue to
    b.oy.d = ABS(Blue.Center.Y - Orange.Center.Y)      '         Orange
  
    b2w = SQR((b.wx.d ^ 2) + (b.wy.d ^ 2))              ' Calculate distances
    b2r = SQR((b.rx.d ^ 2) + (b.ry.d ^ 2))              ' from BLUE marble
    b2g = SQR((b.gx.d ^ 2) + (b.gy.d ^ 2))              ' to every other
    b2c = SQR((b.cx.d ^ 2) + (b.cy.d ^ 2))              ' colored marble on
    b2cy = SQR((b.cyx.d ^ 2) + (b.cyy.d ^ 2))           ' the screen. (Uses a
    b2p = SQR((b.px.d ^ 2) + (b.py.d ^ 2))              ' triangulation
    b2o = SQR((b.ox.d ^ 2) + (b.oy.d ^ 2))              ' formula to find the
                                                        ' hypotenuse of a
                                                        ' right triangle...
                                                        ' It's just
                                                        ' A^2 + B^2 = C^2...)

    IF b2w < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Blue.Center.X < White.Center.X THEN
            Add.White.X = RND * 5 + 1
        ELSE
            Add.White.X = -(RND * 5 + 1)
        END IF
        IF Blue.Center.Y < White.Center.Y THEN
            Add.White.Y = RND * 5 + 1
        ELSE
            Add.White.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF b2r < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Blue.Center.X < Red.Center.X THEN
            Add.Red.X = RND * 5 + 1
        ELSE
            Add.Red.X = -(RND * 5 + 1)
        END IF
        IF Blue.Center.Y < Red.Center.Y THEN
            Add.Red.Y = RND * 5 + 1
        ELSE
            Add.Red.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF b2g < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Blue.Center.X < Green.Center.X THEN
            Add.Green.X = RND * 5 + 1
        ELSE
            Add.Green.X = -(RND * 5 + 1)
        END IF
        IF Blue.Center.Y < Green.Center.Y THEN
            Add.Green.Y = RND * 5 + 1
        ELSE
            Add.Green.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF b2c < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Blue.Center.X < Chrome.Center.X THEN
            Add.Chrome.X = RND * 5 + 1
        ELSE
            Add.Chrome.X = -(RND * 5 + 1)
        END IF
        IF Blue.Center.Y < Chrome.Center.Y THEN
            Add.Chrome.Y = RND * 5 + 1
        ELSE
            Add.Chrome.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF b2cy < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Blue.Center.X < Cyan.Center.X THEN
            Add.Cyan.X = RND * 5 + 1
        ELSE
            Add.Cyan.X = -(RND * 5 + 1)
        END IF
        IF Blue.Center.Y < Cyan.Center.Y THEN
            Add.Cyan.Y = RND * 5 + 1
        ELSE
            Add.Cyan.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF b2p < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Blue.Center.X < Purple.Center.X THEN
            Add.Purple.X = RND * 5 + 1
        ELSE
            Add.Purple.X = -(RND * 5 + 1)
        END IF
        IF Blue.Center.Y < Purple.Center.Y THEN
            Add.Purple.Y = RND * 5 + 1
        ELSE
            Add.Purple.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF b2o < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Blue.Center.X < Orange.Center.X THEN
            Add.Orange.X = RND * 5 + 1
        ELSE
            Add.Orange.X = -(RND * 5 + 1)
        END IF
        IF Blue.Center.Y < Orange.Center.Y THEN
            Add.Orange.Y = RND * 5 + 1
        ELSE
            Add.Orange.Y = -(RND * 5 + 1)
        END IF
    END IF

END SUB

SUB Check.Chrome

    c.wx.d = ABS(Chrome.Center.X - White.Center.X)      ' Chrome to
    c.wy.d = ABS(Chrome.Center.Y - White.Center.Y)      '           White
    c.rx.d = ABS(Chrome.Center.X - Red.Center.X)        ' Chrome to
    c.ry.d = ABS(Chrome.Center.Y - Red.Center.Y)        '           Red
    c.gx.d = ABS(Chrome.Center.X - Green.Center.X)      ' Chrome to
    c.gy.d = ABS(Chrome.Center.Y - Green.Center.Y)      '           Green
    c.bx.d = ABS(Chrome.Center.X - Blue.Center.X)       ' Chrome to
    c.by.d = ABS(Chrome.Center.Y - Blue.Center.Y)       '           Blue
    c.cyx.d = ABS(Chrome.Center.X - Cyan.Center.X)      ' Chrome to
    c.cyy.d = ABS(Chrome.Center.Y - Cyan.Center.Y)      '           Cyan
    c.px.d = ABS(Chrome.Center.X - Purple.Center.X)     ' Chrome to
    c.py.d = ABS(Chrome.Center.Y - Purple.Center.Y)     '           Purple
    c.ox.d = ABS(Chrome.Center.X - Orange.Center.X)     ' Chrome to
    c.oy.d = ABS(Chrome.Center.Y - Orange.Center.Y)     '           Orange
 
    c2w = SQR((c.wx.d ^ 2) + (c.wy.d ^ 2))              ' Calculate distances
    c2r = SQR((c.rx.d ^ 2) + (c.ry.d ^ 2))              ' from CHROME marble
    c2g = SQR((c.gx.d ^ 2) + (c.gy.d ^ 2))              ' to every other
    c2b = SQR((c.bx.d ^ 2) + (c.by.d ^ 2))              ' colored marble on
    c2cy = SQR((c.cyx.d ^ 2) + (c.cyy.d ^ 2))           ' the screen. (Uses a
    c2p = SQR((c.px.d ^ 2) + (c.py.d ^ 2))              ' triangulation
    c2o = SQR((c.ox.d ^ 2) + (c.oy.d ^ 2))              ' formula to find the
                                                        ' hypotenuse of a
                                                        ' right triangle...
                                                        ' It's just
                                                        ' A^2 + B^2 = C^2...)

    IF c2w < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Chrome.Center.X < White.Center.X THEN
            Add.White.X = RND * 5 + 1
        ELSE
            Add.White.X = -(RND * 5 + 1)
        END IF
        IF Chrome.Center.Y < White.Center.Y THEN
            Add.White.Y = RND * 5 + 1
        ELSE
            Add.White.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF c2r < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Chrome.Center.X < Red.Center.X THEN
            Add.Red.X = RND * 5 + 1
        ELSE
            Add.Red.X = -(RND * 5 + 1)
        END IF
        IF Chrome.Center.Y < Red.Center.Y THEN
            Add.Red.Y = RND * 5 + 1
        ELSE
            Add.Red.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF c2g < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Chrome.Center.X < Green.Center.X THEN
            Add.Green.X = RND * 5 + 1
        ELSE
            Add.Green.X = -(RND * 5 + 1)
        END IF
        IF Chrome.Center.Y < Green.Center.Y THEN
            Add.Green.Y = RND * 5 + 1
        ELSE
            Add.Green.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF c2b < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Chrome.Center.X < Blue.Center.X THEN
            Add.Blue.X = RND * 5 + 1
        ELSE
            Add.Blue.X = -(RND * 5 + 1)
        END IF
        IF Chrome.Center.Y < Blue.Center.Y THEN
            Add.Blue.Y = RND * 5 + 1
        ELSE
            Add.Blue.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF c2cy < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Chrome.Center.X < Cyan.Center.X THEN
            Add.Cyan.X = RND * 5 + 1
        ELSE
            Add.Cyan.X = -(RND * 5 + 1)
        END IF
        IF Chrome.Center.Y < Cyan.Center.Y THEN
            Add.Cyan.Y = RND * 5 + 1
        ELSE
            Add.Cyan.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF c2p < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Chrome.Center.X < Purple.Center.X THEN
            Add.Purple.X = RND * 5 + 1
        ELSE
            Add.Purple.X = -(RND * 5 + 1)
        END IF
        IF Chrome.Center.Y < Purple.Center.Y THEN
            Add.Purple.Y = RND * 5 + 1
        ELSE
            Add.Purple.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF c2o < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Chrome.Center.X < Orange.Center.X THEN
            Add.Orange.X = RND * 5 + 1
        ELSE
            Add.Orange.X = -(RND * 5 + 1)
        END IF
        IF Chrome.Center.Y < Orange.Center.Y THEN
            Add.Orange.Y = RND * 5 + 1
        ELSE
            Add.Orange.Y = -(RND * 5 + 1)
        END IF
    END IF

END SUB

SUB Check.Cyan

    cy.wx.d = ABS(Cyan.Center.X - White.Center.X)       ' Cyan to
    cy.wy.d = ABS(Cyan.Center.Y - White.Center.Y)       '         White
    cy.rx.d = ABS(Cyan.Center.X - Red.Center.X)         ' Cyan to
    cy.ry.d = ABS(Cyan.Center.Y - Red.Center.Y)         '         Red
    cy.gx.d = ABS(Cyan.Center.X - Green.Center.X)       ' Cyan to
    cy.gy.d = ABS(Cyan.Center.Y - Green.Center.Y)       '         Green
    cy.bx.d = ABS(Cyan.Center.X - Blue.Center.X)        ' Cyan to
    cy.by.d = ABS(Cyan.Center.Y - Blue.Center.Y)        '         Blue
    cy.cx.d = ABS(Cyan.Center.X - Chrome.Center.X)      ' Cyan to
    cy.cy.d = ABS(Cyan.Center.Y - Chrome.Center.Y)      '         Chrome
    cy.px.d = ABS(Cyan.Center.X - Purple.Center.X)      ' Cyan to
    cy.py.d = ABS(Cyan.Center.Y - Purple.Center.Y)      '         Purple
    cy.ox.d = ABS(Cyan.Center.X - Orange.Center.X)      ' Cyan to
    cy.oy.d = ABS(Cyan.Center.Y - Orange.Center.Y)      '         Orange

    cy2w = SQR((cy.wx.d ^ 2) + (cy.wy.d ^ 2))           ' Calculate distances
    cy2r = SQR((cy.rx.d ^ 2) + (cy.ry.d ^ 2))           ' from CYAN marble
    cy2g = SQR((cy.gx.d ^ 2) + (cy.gy.d ^ 2))           ' to every other
    cy2b = SQR((cy.bx.d ^ 2) + (cy.by.d ^ 2))           ' colored marble on
    cy2c = SQR((cy.cx.d ^ 2) + (cy.cy.d ^ 2))           ' the screen. (Uses a
    cy2p = SQR((cy.px.d ^ 2) + (cy.py.d ^ 2))           ' triangulation
    cy2o = SQR((cy.ox.d ^ 2) + (cy.oy.d ^ 2))           ' formula to find the
                                                        ' hypotenuse of a
                                                        ' right triangle...
                                                        ' It's just
                                                        ' A^2 + B^2 = C^2...)

    IF cy2w < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Cyan.Center.X < White.Center.X THEN
            Add.White.X = RND * 5 + 1
        ELSE
            Add.White.X = -(RND * 5 + 1)
        END IF
        IF Cyan.Center.Y < White.Center.Y THEN
            Add.White.Y = RND * 5 + 1
        ELSE
            Add.White.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF cy2r < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Cyan.Center.X < Red.Center.X THEN
            Add.Red.X = RND * 5 + 1
        ELSE
            Add.Red.X = -(RND * 5 + 1)
        END IF
        IF Cyan.Center.Y < Red.Center.Y THEN
            Add.Red.Y = RND * 5 + 1
        ELSE
            Add.Red.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF cy2g < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Cyan.Center.X < Green.Center.X THEN
            Add.Green.X = RND * 5 + 1
        ELSE
            Add.Green.X = -(RND * 5 + 1)
        END IF
        IF Cyan.Center.Y < Green.Center.Y THEN
            Add.Green.Y = RND * 5 + 1
        ELSE
            Add.Green.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF cy2b < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Cyan.Center.X < Blue.Center.X THEN
            Add.Blue.X = RND * 5 + 1
        ELSE
            Add.Blue.X = -(RND * 5 + 1)
        END IF
        IF Cyan.Center.Y < Blue.Center.Y THEN
            Add.Blue.Y = RND * 5 + 1
        ELSE
            Add.Blue.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF cy2c < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Cyan.Center.X < Chrome.Center.X THEN
            Add.Chrome.X = RND * 5 + 1
        ELSE
            Add.Chrome.X = -(RND * 5 + 1)
        END IF
        IF Cyan.Center.Y < Chrome.Center.Y THEN
            Add.Chrome.Y = RND * 5 + 1
        ELSE
            Add.Chrome.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF cy2p < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Cyan.Center.X < Purple.Center.X THEN
            Add.Purple.X = RND * 5 + 1
        ELSE
            Add.Purple.X = -(RND * 5 + 1)
        END IF
        IF Cyan.Center.Y < Purple.Center.Y THEN
            Add.Purple.Y = RND * 5 + 1
        ELSE
            Add.Purple.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF cy2o < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Cyan.Center.X < Orange.Center.X THEN
            Add.Orange.X = RND * 5 + 1
        ELSE
            Add.Orange.X = -(RND * 5 + 1)
        END IF
        IF Cyan.Center.Y < Orange.Center.Y THEN
            Add.Orange.Y = RND * 5 + 1
        ELSE
            Add.Orange.Y = -(RND * 5 + 1)
        END IF
    END IF

END SUB

SUB Check.Green

    g.wx.d = ABS(Green.Center.X - White.Center.X)       ' Green to
    g.wy.d = ABS(Green.Center.Y - White.Center.Y)       '          White
    g.rx.d = ABS(Green.Center.X - Red.Center.X)         ' Green to
    g.ry.d = ABS(Green.Center.Y - Red.Center.Y)         '          Red
    g.bx.d = ABS(Green.Center.X - Blue.Center.X)        ' Green to
    g.by.d = ABS(Green.Center.Y - Blue.Center.Y)        '          Blue
    g.cx.d = ABS(Green.Center.X - Chrome.Center.X)      ' Green to
    g.cy.d = ABS(Green.Center.Y - Chrome.Center.Y)      '          Chrome
    g.cyx.d = ABS(Green.Center.X - Cyan.Center.X)       ' Green to
    g.cyy.d = ABS(Green.Center.Y - Cyan.Center.Y)       '          Cyan
    g.px.d = ABS(Green.Center.X - Purple.Center.X)      ' Green to
    g.py.d = ABS(Green.Center.Y - Purple.Center.Y)      '          Purple
    g.ox.d = ABS(Green.Center.X - Orange.Center.X)      ' Green to
    g.oy.d = ABS(Green.Center.Y - Orange.Center.Y)      '          Orange
 
    g2w = SQR((g.wx.d ^ 2) + (g.wy.d ^ 2))              ' Calculate distances
    g2r = SQR((g.rx.d ^ 2) + (g.ry.d ^ 2))              ' from GREEN marble
    g2b = SQR((g.bx.d ^ 2) + (g.by.d ^ 2))              ' to every other
    g2c = SQR((g.cx.d ^ 2) + (g.cy.d ^ 2))              ' colored marble on
    g2cy = SQR((g.cyx.d ^ 2) + (g.cyy.d ^ 2))           ' the screen. (Uses a
    g2p = SQR((g.px.d ^ 2) + (g.py.d ^ 2))              ' triangulation
    g2o = SQR((g.ox.d ^ 2) + (g.oy.d ^ 2))              ' formula to find the
                                                        ' hypotenuse of a
                                                        ' right triangle...
                                                        ' It's just
                                                        ' A^2 + B^2 = C^2...)

    IF g2w < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Green.Center.X < White.Center.X THEN
            Add.White.X = RND * 5 + 1
        ELSE
            Add.White.X = -(RND * 5 + 1)
        END IF
        IF Green.Center.Y < White.Center.Y THEN
            Add.White.Y = RND * 5 + 1
        ELSE
            Add.White.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF g2r < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Green.Center.X < Red.Center.X THEN
            Add.Red.X = RND * 5 + 1
        ELSE
            Add.Red.X = -(RND * 5 + 1)
        END IF
        IF Green.Center.Y < Red.Center.Y THEN
            Add.Red.Y = RND * 5 + 1
        ELSE
            Add.Red.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF g2b < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Green.Center.X < Blue.Center.X THEN
            Add.Blue.X = RND * 5 + 1
        ELSE
            Add.Blue.X = -(RND * 5 + 1)
        END IF
        IF Green.Center.Y < Blue.Center.Y THEN
            Add.Blue.Y = RND * 5 + 1
        ELSE
            Add.Blue.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF g2c < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Green.Center.X < Chrome.Center.X THEN
            Add.Chrome.X = RND * 5 + 1
        ELSE
            Add.Chrome.X = -(RND * 5 + 1)
        END IF
        IF Green.Center.Y < Chrome.Center.Y THEN
            Add.Chrome.Y = RND * 5 + 1
        ELSE
            Add.Chrome.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF g2cy < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Green.Center.X < Cyan.Center.X THEN
            Add.Cyan.X = RND * 5 + 1
        ELSE
            Add.Cyan.X = -(RND * 5 + 1)
        END IF
        IF Green.Center.Y < Cyan.Center.Y THEN
            Add.Cyan.Y = RND * 5 + 1
        ELSE
            Add.Cyan.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF g2p < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Green.Center.X < Purple.Center.X THEN
            Add.Purple.X = RND * 5 + 1
        ELSE
            Add.Purple.X = -(RND * 5 + 1)
        END IF
        IF Green.Center.Y < Purple.Center.Y THEN
            Add.Purple.Y = RND * 5 + 1
        ELSE
            Add.Purple.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF g2o < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Green.Center.X < Orange.Center.X THEN
            Add.Orange.X = RND * 5 + 1
        ELSE
            Add.Orange.X = -(RND * 5 + 1)
        END IF
        IF Green.Center.Y < Orange.Center.Y THEN
            Add.Orange.Y = RND * 5 + 1
        ELSE
            Add.Orange.Y = -(RND * 5 + 1)
        END IF
    END IF

END SUB

SUB Check.Orange

    o.wx.d = ABS(Orange.Center.X - White.Center.X)      ' Orange to
    o.wy.d = ABS(Orange.Center.Y - White.Center.Y)      '           White
    o.rx.d = ABS(Orange.Center.X - Red.Center.X)        ' Orange to
    o.ry.d = ABS(Orange.Center.Y - Red.Center.Y)        '           Red
    o.gx.d = ABS(Orange.Center.X - Green.Center.X)      ' Orange to
    o.gy.d = ABS(Orange.Center.Y - Green.Center.Y)      '           Green
    o.bx.d = ABS(Orange.Center.X - Blue.Center.X)       ' Orange to
    o.by.d = ABS(Orange.Center.Y - Blue.Center.Y)       '           Blue
    o.cx.d = ABS(Orange.Center.X - Chrome.Center.X)     ' Orange to
    o.cy.d = ABS(Orange.Center.Y - Chrome.Center.Y)     '           Chrome
    o.cyx.d = ABS(Orange.Center.X - Cyan.Center.X)      ' Orange to
    o.cyy.d = ABS(Orange.Center.Y - Cyan.Center.Y)      '           Cyan
    o.px.d = ABS(Orange.Center.X - Purple.Center.X)     ' Orange to
    o.py.d = ABS(Orange.Center.Y - Purple.Center.Y)     '           Purple
  
    o2w = SQR((o.wx.d ^ 2) + (o.wy.d ^ 2))              ' Calculate distances
    o2r = SQR((o.rx.d ^ 2) + (o.ry.d ^ 2))              ' from ORANGE marble
    o2g = SQR((o.gx.d ^ 2) + (o.gy.d ^ 2))              ' to every other
    o2b = SQR((o.bx.d ^ 2) + (o.by.d ^ 2))              ' colored marble on
    o2c = SQR((o.cx.d ^ 2) + (o.cy.d ^ 2))              ' the screen. (Uses a
    o2cy = SQR((o.cyx.d ^ 2) + (o.cyy.d ^ 2))           ' triangulation
    o2p = SQR((o.px.d ^ 2) + (o.py.d ^ 2))              ' formula to find the
                                                        ' hypotenuse of a
                                                        ' right triangle...
                                                        ' It's just
                                                        ' A^2 + B^2 = C^2...)

    IF o2w < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Orange.Center.X < White.Center.X THEN
            Add.White.X = RND * 5 + 1
        ELSE
            Add.White.X = -(RND * 5 + 1)
        END IF
        IF Orange.Center.Y < White.Center.Y THEN
            Add.White.Y = RND * 5 + 1
        ELSE
            Add.White.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF o2r < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Orange.Center.X < Red.Center.X THEN
            Add.Red.X = RND * 5 + 1
        ELSE
            Add.Red.X = -(RND * 5 + 1)
        END IF
        IF Orange.Center.Y < Red.Center.Y THEN
            Add.Red.Y = RND * 5 + 1
        ELSE
            Add.Red.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF o2g < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Orange.Center.X < Green.Center.X THEN
            Add.Green.X = RND * 5 + 1
        ELSE
            Add.Green.X = -(RND * 5 + 1)
        END IF
        IF Orange.Center.Y < Green.Center.Y THEN
            Add.Green.Y = RND * 5 + 1
        ELSE
            Add.Green.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF o2b < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Orange.Center.X < Blue.Center.X THEN
            Add.Blue.X = RND * 5 + 1
        ELSE
            Add.Blue.X = -(RND * 5 + 1)
        END IF
        IF Orange.Center.Y < Blue.Center.Y THEN
            Add.Blue.Y = RND * 5 + 1
        ELSE
            Add.Blue.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF o2c < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Orange.Center.X < Chrome.Center.X THEN
            Add.Chrome.X = RND * 5 + 1
        ELSE
            Add.Chrome.X = -(RND * 5 + 1)
        END IF
        IF Orange.Center.Y < Chrome.Center.Y THEN
            Add.Chrome.Y = RND * 5 + 1
        ELSE
            Add.Chrome.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF o2cy < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Orange.Center.X < Cyan.Center.X THEN
            Add.Cyan.X = RND * 5 + 1
        ELSE
            Add.Cyan.X = -(RND * 5 + 1)
        END IF
        IF Orange.Center.Y < Cyan.Center.Y THEN
            Add.Cyan.Y = RND * 5 + 1
        ELSE
            Add.Cyan.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF o2p < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Orange.Center.X < Purple.Center.X THEN
            Add.Purple.X = RND * 5 + 1
        ELSE
            Add.Purple.X = -(RND * 5 + 1)
        END IF
        IF Orange.Center.Y < Purple.Center.Y THEN
            Add.Purple.Y = RND * 5 + 1
        ELSE
            Add.Purple.Y = -(RND * 5 + 1)
        END IF
    END IF

END SUB

SUB Check.Purple

    p.wx.d = ABS(Purple.Center.X - White.Center.X)      ' Purple to
    p.wy.d = ABS(Purple.Center.Y - White.Center.Y)      '           White
    p.rx.d = ABS(Purple.Center.X - Red.Center.X)        ' Purple to
    p.ry.d = ABS(Purple.Center.Y - Red.Center.Y)        '           Red
    p.gx.d = ABS(Purple.Center.X - Green.Center.X)      ' Purple to
    p.gy.d = ABS(Purple.Center.Y - Green.Center.Y)      '           Green
    p.bx.d = ABS(Purple.Center.X - Blue.Center.X)       ' Purple to
    p.by.d = ABS(Purple.Center.Y - Blue.Center.Y)       '           Blue
    p.cx.d = ABS(Purple.Center.X - Chrome.Center.X)     ' Purple to
    p.cy.d = ABS(Purple.Center.Y - Chrome.Center.Y)     '           Chrome
    p.cyx.d = ABS(Purple.Center.X - Cyan.Center.X)      ' Purple to
    p.cyy.d = ABS(Purple.Center.Y - Cyan.Center.Y)      '           Cyan
    p.ox.d = ABS(Purple.Center.X - Orange.Center.X)     ' Purple to
    p.oy.d = ABS(Purple.Center.Y - Orange.Center.Y)     '           Orange

    p2w = SQR((p.wx.d ^ 2) + (p.wy.d ^ 2))              ' Calculate distances
    p2r = SQR((p.rx.d ^ 2) + (p.ry.d ^ 2))              ' from PURPLE marble
    p2g = SQR((p.gx.d ^ 2) + (p.gy.d ^ 2))              ' to every other
    p2b = SQR((p.bx.d ^ 2) + (p.by.d ^ 2))              ' colored marble on
    p2c = SQR((p.cx.d ^ 2) + (p.cy.d ^ 2))              ' triangulation
    p2cy = SQR((p.cyx.d ^ 2) + (p.cyy.d ^ 2))           ' the screen. (Uses a
    p2o = SQR((p.ox.d ^ 2) + (p.oy.d ^ 2))              ' formula to find the
                                                        ' hypotenuse of a
                                                        ' right triangle...
                                                        ' It's just
                                                        ' A^2 + B^2 = C^2...)

    IF p2w < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Purple.Center.X < White.Center.X THEN
            Add.White.X = RND * 5 + 1
        ELSE
            Add.White.X = -(RND * 5 + 1)
        END IF
        IF Purple.Center.Y < White.Center.Y THEN
            Add.White.Y = RND * 5 + 1
        ELSE
            Add.White.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF p2r < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Purple.Center.X < Red.Center.X THEN
            Add.Red.X = RND * 5 + 1
        ELSE
            Add.Red.X = -(RND * 5 + 1)
        END IF
        IF Purple.Center.Y < Red.Center.Y THEN
            Add.Red.Y = RND * 5 + 1
        ELSE
            Add.Red.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF p2g < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Purple.Center.X < Green.Center.X THEN
            Add.Green.X = RND * 5 + 1
        ELSE
            Add.Green.X = -(RND * 5 + 1)
        END IF
        IF Purple.Center.Y < Green.Center.Y THEN
            Add.Green.Y = RND * 5 + 1
        ELSE
            Add.Green.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF p2b < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Purple.Center.X < Blue.Center.X THEN
            Add.Blue.X = RND * 5 + 1
        ELSE
            Add.Blue.X = -(RND * 5 + 1)
        END IF
        IF Purple.Center.Y < Blue.Center.Y THEN
            Add.Blue.Y = RND * 5 + 1
        ELSE
            Add.Blue.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF p2c < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Purple.Center.X < Chrome.Center.X THEN
            Add.Chrome.X = RND * 5 + 1
        ELSE
            Add.Chrome.X = -(RND * 5 + 1)
        END IF
        IF Purple.Center.Y < Chrome.Center.Y THEN
            Add.Chrome.Y = RND * 5 + 1
        ELSE
            Add.Chrome.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF p2cy < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Purple.Center.X < Cyan.Center.X THEN
            Add.Cyan.X = RND * 5 + 1
        ELSE
            Add.Cyan.X = -(RND * 5 + 1)
        END IF
        IF Purple.Center.Y < Cyan.Center.Y THEN
            Add.Cyan.Y = RND * 5 + 1
        ELSE
            Add.Cyan.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF p2o < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Purple.Center.X < Orange.Center.X THEN
            Add.Orange.X = RND * 5 + 1
        ELSE
            Add.Orange.X = -(RND * 5 + 1)
        END IF
        IF Purple.Center.Y < Orange.Center.Y THEN
            Add.Orange.Y = RND * 5 + 1
        ELSE
            Add.Orange.Y = -(RND * 5 + 1)
        END IF
    END IF

END SUB

SUB Check.Red

    r.wx.d = ABS(Red.Center.X - White.Center.X)       ' Red to
    r.wy.d = ABS(Red.Center.Y - White.Center.Y)       '        White
    r.gx.d = ABS(Red.Center.X - Green.Center.X)       ' Red to
    r.gy.d = ABS(Red.Center.Y - Green.Center.Y)       '        Green
    r.bx.d = ABS(Red.Center.X - Blue.Center.X)        ' Red to
    r.by.d = ABS(Red.Center.Y - Blue.Center.Y)        '        Blue
    r.cx.d = ABS(Red.Center.X - Chrome.Center.X)      ' Red to
    r.cy.d = ABS(Red.Center.Y - Chrome.Center.Y)      '        Chrome
    r.cyx.d = ABS(Red.Center.X - Cyan.Center.X)       ' Red to
    r.cyy.d = ABS(Red.Center.Y - Cyan.Center.Y)       '        Cyan
    r.px.d = ABS(Red.Center.X - Purple.Center.X)      ' Red to
    r.py.d = ABS(Red.Center.Y - Purple.Center.Y)      '        Purple
    r.ox.d = ABS(Red.Center.X - Orange.Center.X)      ' Red to
    r.oy.d = ABS(Red.Center.Y - Orange.Center.Y)      '        Orange
 
    r2w = SQR((r.wx.d ^ 2) + (r.wy.d ^ 2))              ' Calculate distances
    r2g = SQR((r.gx.d ^ 2) + (r.gy.d ^ 2))              ' from RED marble
    r2b = SQR((r.bx.d ^ 2) + (r.by.d ^ 2))              ' to every other
    r2c = SQR((r.cx.d ^ 2) + (r.cy.d ^ 2))              ' colored marble on
    r2cy = SQR((r.cyx.d ^ 2) + (r.cyy.d ^ 2))           ' the screen. (Uses a
    r2p = SQR((r.px.d ^ 2) + (r.py.d ^ 2))              ' triangulation
    r2o = SQR((r.ox.d ^ 2) + (r.oy.d ^ 2))              ' formula to find the
                                                        ' hypotenuse of a
                                                        ' right triangle...
                                                        ' It's just
                                                        ' A^2 + B^2 = C^2...)

    IF r2w < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Red.Center.X < White.Center.X THEN
            Add.White.X = RND * 5 + 1
        ELSE
            Add.White.X = -(RND * 5 + 1)
        END IF
        IF Red.Center.Y < White.Center.Y THEN
            Add.White.Y = RND * 5 + 1
        ELSE
            Add.White.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF r2g < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Red.Center.X < Green.Center.X THEN
            Add.Green.X = RND * 5 + 1
        ELSE
            Add.Green.X = -(RND * 5 + 1)
        END IF
        IF Red.Center.Y < Green.Center.Y THEN
            Add.Green.Y = RND * 5 + 1
        ELSE
            Add.Green.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF r2b < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Red.Center.X < Blue.Center.X THEN
            Add.Blue.X = RND * 5 + 1
        ELSE
            Add.Blue.X = -(RND * 5 + 1)
        END IF
        IF Red.Center.Y < Blue.Center.Y THEN
            Add.Blue.Y = RND * 5 + 1
        ELSE
            Add.Blue.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF r2c < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Red.Center.X < Chrome.Center.X THEN
            Add.Chrome.X = RND * 5 + 1
        ELSE
            Add.Chrome.X = -(RND * 5 + 1)
        END IF
        IF Red.Center.Y < Chrome.Center.Y THEN
            Add.Chrome.Y = RND * 5 + 1
        ELSE
            Add.Chrome.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF r2cy < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Red.Center.X < Cyan.Center.X THEN
            Add.Cyan.X = RND * 5 + 1
        ELSE
            Add.Cyan.X = -(RND * 5 + 1)
        END IF
        IF Red.Center.Y < Cyan.Center.Y THEN
            Add.Cyan.Y = RND * 5 + 1
        ELSE
            Add.Cyan.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF r2p < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Red.Center.X < Purple.Center.X THEN
            Add.Purple.X = RND * 5 + 1
        ELSE
            Add.Purple.X = -(RND * 5 + 1)
        END IF
        IF Red.Center.Y < Purple.Center.Y THEN
            Add.Purple.Y = RND * 5 + 1
        ELSE
            Add.Purple.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF r2o < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF Red.Center.X < Orange.Center.X THEN
            Add.Orange.X = RND * 5 + 1
        ELSE
            Add.Orange.X = -(RND * 5 + 1)
        END IF
        IF Red.Center.Y < Orange.Center.Y THEN
            Add.Orange.Y = RND * 5 + 1
        ELSE
            Add.Orange.Y = -(RND * 5 + 1)
        END IF
    END IF

END SUB

SUB Check.White

    w.rx.d = ABS(White.Center.X - Red.Center.X)         ' White to
    w.ry.d = ABS(White.Center.Y - Red.Center.Y)         '          Red
    w.gx.d = ABS(White.Center.X - Green.Center.X)       ' White to
    w.gy.d = ABS(White.Center.Y - Green.Center.Y)       '          Green
    w.bx.d = ABS(White.Center.X - Blue.Center.X)        ' White to
    w.by.d = ABS(White.Center.Y - Blue.Center.Y)        '          Blue
    w.cx.d = ABS(White.Center.X - Chrome.Center.X)      ' White to
    w.cy.d = ABS(White.Center.Y - Chrome.Center.Y)      '          Chrome
    w.cyx.d = ABS(White.Center.X - Cyan.Center.X)       ' White to
    w.cyy.d = ABS(White.Center.Y - Cyan.Center.Y)       '          Cyan
    w.px.d = ABS(White.Center.X - Purple.Center.X)      ' White to
    w.py.d = ABS(White.Center.Y - Purple.Center.Y)      '          Purple
    w.ox.d = ABS(White.Center.X - Orange.Center.X)      ' White to
    w.oy.d = ABS(White.Center.Y - Orange.Center.Y)      '          Orange
   
    w2r = SQR((w.rx.d ^ 2) + (w.ry.d ^ 2))              ' Calculate distances
    w2g = SQR((w.gx.d ^ 2) + (w.gy.d ^ 2))              ' from WHITE marble
    w2b = SQR((w.bx.d ^ 2) + (w.by.d ^ 2))              ' to every other
    w2c = SQR((w.cx.d ^ 2) + (w.cy.d ^ 2))              ' colored marble on
    w2cy = SQR((w.cyx.d ^ 2) + (w.cyy.d ^ 2))           ' the screen. (Uses a
    w2p = SQR((w.px.d ^ 2) + (w.py.d ^ 2))              ' triangulation
    w2o = SQR((w.ox.d ^ 2) + (w.oy.d ^ 2))              ' formula to find the
                                                        ' hypotenuse of a
                                                        ' right triangle...
                                                        ' It's just
                                                        ' A^2 + B^2 = C^2...)

    IF w2r < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF White.Center.X < Red.Center.X THEN
            Add.Red.X = RND * 5 + 1
        ELSE
            Add.Red.X = -(RND * 5 + 1)
        END IF
        IF White.Center.Y < Red.Center.Y THEN
            Add.Red.Y = RND * 5 + 1
        ELSE
            Add.Red.Y = -(RND * 5 + 1)
        END IF
    END IF
 
    IF w2g < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF White.Center.X < Green.Center.X THEN
            Add.Green.X = RND * 5 + 1
        ELSE
            Add.Green.X = -(RND * 5 + 1)
        END IF
        IF White.Center.Y < Green.Center.Y THEN
            Add.Green.Y = RND * 5 + 1
        ELSE
            Add.Green.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF w2b < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF White.Center.X < Blue.Center.X THEN
            Add.Blue.X = RND * 5 + 1
        ELSE
            Add.Blue.X = -(RND * 5 + 1)
        END IF
        IF White.Center.Y < Blue.Center.Y THEN
            Add.Blue.Y = RND * 5 + 1
        ELSE
            Add.Blue.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF w2c < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF White.Center.X < Chrome.Center.X THEN
            Add.Chrome.X = RND * 5 + 1
        ELSE
            Add.Chrome.X = -(RND * 5 + 1)
        END IF
        IF White.Center.Y < Chrome.Center.Y THEN
            Add.Chrome.Y = RND * 5 + 1
        ELSE
            Add.Chrome.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF w2cy < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF White.Center.X < Cyan.Center.X THEN
            Add.Cyan.X = RND * 5 + 1
        ELSE
            Add.Cyan.X = -(RND * 5 + 1)
        END IF
        IF White.Center.Y < Cyan.Center.Y THEN
            Add.Cyan.Y = RND * 5 + 1
        ELSE
            Add.Cyan.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF w2p < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF White.Center.X < Purple.Center.X THEN
            Add.Purple.X = RND * 5 + 1
        ELSE
            Add.Purple.X = -(RND * 5 + 1)
        END IF
        IF White.Center.Y < Purple.Center.Y THEN
            Add.Purple.Y = RND * 5 + 1
        ELSE
            Add.Purple.Y = -(RND * 5 + 1)
        END IF
    END IF

    IF w2o < Marble.Radius * 2 THEN
        'SOUND 2500, .1
        IF White.Center.X < Orange.Center.X THEN
            Add.Orange.X = RND * 5 + 1
        ELSE
            Add.Orange.X = -(RND * 5 + 1)
        END IF
        IF White.Center.Y < Orange.Center.Y THEN
            Add.Orange.Y = RND * 5 + 1
        ELSE
            Add.Orange.Y = -(RND * 5 + 1)
        END IF
    END IF

END SUB

SUB End.Screen


WIDTH 80                                                ' Put back into text
                                                        ' mode...

OUT &H3C8, 7                                            ' We're printing with
    OUT &H3C9, 0                                        ' color 7, so we want
    OUT &H3C9, 0                                        ' it to black to
    OUT &H3C9, 0                                        ' start with...

'//** Print our dirty message¿ ;) **\\
    PRINT "code: matthew.pulley"
    PRINT
    PRINT CHR$(34) + "Hope ya had fun playin' with my balls!" + CHR$(34)
    PRINT
    PRINT SPACE$(14) + "- dizzy_photon@hotmail.com"

FOR Hue = 0 TO 52                                       ' The system color 7
    WAIT &H3DA, 8                                       ' is RGB 52, a bright
    WAIT &H3DA, 8, 8                                    ' shade of grey. So,
    WAIT &H3DA, 8                                       ' we delay a little
    WAIT &H3DA, 8, 8                                    ' bit and then start
    OUT &H3C8, 7                                        ' bringing the value
        OUT &H3C9, Hue                                  ' up from 0 until it
        OUT &H3C9, Hue                                  ' reaches 52, fading
        OUT &H3C9, Hue                                  ' in the screen...
NEXT

END SUB

SUB Fade.Out

DO
   
    WAIT &H3DA, 8
    WAIT &H3DA, 8, 8
    WAIT &H3DA, 8
    WAIT &H3DA, 8, 8

    FOR Colr = 0 TO 255
        OUT &H3C7, Colr
            RedHue = INP(&H3C9)
            GreenHue = INP(&H3C9)
            BlueHue = INP(&H3C9)

        IF RedHue > 0 THEN RedHue = RedHue - 1
        IF GreenHue > 0 THEN GreenHue = GreenHue - 1
        IF BlueHue > 0 THEN BlueHue = BlueHue - 1

        OUT &H3C8, Colr
            OUT &H3C9, RedHue
            OUT &H3C9, GreenHue
            OUT &H3C9, BlueHue

    NEXT

    OUT &H3C7, 15
        RedHue = INP(&H3C9)
        GreenHue = INP(&H3C9)
        BlueHue = INP(&H3C9)

    IF RedHue = 0 AND GreenHue = 0 AND BlueHue = 0 THEN
        ExitFlag = NOT ExitFlag
    END IF

LOOP WHILE NOT ExitFlag

END SUB

FUNCTION Get.Key

    DEF SEG = &H40                                      ' SEG now points to
                                                        ' keyboard...
                                                        
    POKE &H1A, PEEK(&H1C)                               ' Point from the head
                                                        ' to the tail,
                                                        ' emptying any
                                                        ' keypresses that were
                                                        ' waiting in the
                                                        ' buffer...

    Get.Key = INP(&H60)                                 ' Check keyboard on
                                                        ' system level...

END FUNCTION

SUB Init.Message

Msg$ = "Ever get that feeling like you've just lost your marbles?!? Well, I "
Msg$ = Msg$ + "know where mine are! Unfortunately, they're always "
Msg$ = Msg$ + "fighting... " + SPACE$(20) + "dizzy_photon@hotmail.com"
Msg$ = Msg$ + SPACE$(20)

END SUB

SUB Marbles (w.X, w.Y, r.X, r.Y, g.X, g.Y, b.X, b.Y, c.X, c.Y, cy.X, cy.Y, p.X, p.Y, o.X, o.Y)

    REDIM Buffer(32001)
    Buffer(0) = 2560
    Buffer(1) = 187

    Buffset& = VARPTR(Buffer(2))
   
    '//** --------------------------------------------------------------------
    '||** We place our stars first, so that the marbles appear in front...
    '\\** --------------------------------------------------------------------
    DEF SEG = VARSEG(Buffer(0))
    FOR t = 0 TO Max.Stars
      
        Star(t).z = Star(t).z - Speed!
      
           
        IF Direction = 1 THEN                           ' Our stars are moving
            IF Star(t).z < 1 THEN                       ' toward the screen...
                Star(t).x = RND * 16384 - 8192
                Star(t).y = RND * 8192 - 4096
                Star(t).z = 63
            END IF
        ELSE                                            ' Or away from the
            IF Star(t).z > 63 THEN                      ' screen...
                Star(t).x = RND * 16384 - 8192
                Star(t).y = RND * 8192 - 4096
                Star(t).z = 1
            END IF
        END IF
       
        x = (Star(t).x / Star(t).z) + Center.X
        y = (Star(t).y / Star(t).z) + Center.Y
        IF x > 0 AND x < 320 AND y > 0 AND y < 187 THEN
            POKE (y * 320&) + Buffset& + x, (-(Star(t).z - 1) / 4) + 31
        END IF
    NEXT
   
   
    '//** --------------------------------------------------------------------
    '||** And now we start in on the marbles...
    '\\** --------------------------------------------------------------------
    w.Offset& = VARPTR(Marble(White * bEpi)) + 4         ' Offet of our White,
    r.Offset& = VARPTR(Marble(Red * bEpi)) + 4           ' Red...
    g.Offset& = VARPTR(Marble(Green * bEpi)) + 4         ' Green...
    b.Offset& = VARPTR(Marble(Blue * bEpi)) + 4          ' Blue...
    c.Offset& = VARPTR(Marble(Chrome * bEpi)) + 4        ' Chrome...
    cy.Offset& = VARPTR(Marble(Cyan * bEpi)) + 4         ' Cyan...
    p.Offset& = VARPTR(Marble(Purple * bEpi)) + 4        ' Purple...
    o.Offset& = VARPTR(Marble(Orange * bEpi)) + 4        ' and Orange marbles

    FOR x = 0 TO 11
        FOR y = 0 TO 9
           
            DEF SEG = VARSEG(Marble(0))
           
            w.Colr = PEEK((y * 12) + w.Offset& + x)
            r.Colr = PEEK((y * 12) + r.Offset& + x)
            g.Colr = PEEK((y * 12) + g.Offset& + x)
            b.Colr = PEEK((y * 12) + b.Offset& + x)
            c.Colr = PEEK((y * 12) + c.Offset& + x)
            cy.Colr = PEEK((y * 12) + cy.Offset& + x)
            p.Colr = PEEK((y * 12) + p.Offset& + x)
            o.Colr = PEEK((y * 12) + o.Offset& + x)
           
            DEF SEG = VARSEG(Buffer(0))
           
            IF w.Colr > 0 THEN
           
            IF w.X + x > -1 AND w.X + x < 320 AND w.Y + y > -1 AND w.Y + y < 187 THEN
                POKE ((y + w.Y) * 320&) + Buffset& + (w.X + x), w.Colr
            END IF
            IF r.X + x > -1 AND r.X + x < 320 AND r.Y + y > -1 AND r.Y + y < 187 THEN
                POKE ((y + r.Y) * 320&) + Buffset& + (r.X + x), r.Colr
            END IF
            IF g.X + x > -1 AND g.X + x < 320 AND g.Y + y > -1 AND g.Y + y < 187 THEN
                POKE ((y + g.Y) * 320&) + Buffset& + (g.X + x), g.Colr
            END IF
            IF b.X + x > -1 AND b.X + x < 320 AND b.Y + y > -1 AND b.Y + y < 187 THEN
                POKE ((y + b.Y) * 320&) + Buffset& + (b.X + x), b.Colr
            END IF
            IF c.X + x > -1 AND c.X + x < 320 AND c.Y + y > -1 AND c.Y + y < 187 THEN
                POKE ((y + c.Y) * 320&) + Buffset& + (c.X + x), c.Colr
            END IF
            IF cy.X + x > -1 AND cy.X + x < 320 AND cy.Y + y > -1 AND cy.Y + y < 187 THEN
                POKE ((y + cy.Y) * 320&) + Buffset& + (cy.X + x), cy.Colr
            END IF
            IF p.X + x > -1 AND p.X + x < 320 AND p.Y + y > -1 AND p.Y + y < 187 THEN
                POKE ((y + p.Y) * 320&) + Buffset& + (p.X + x), p.Colr
            END IF
            IF o.X + x > -1 AND o.X + x < 320 AND o.Y + y > -1 AND o.Y + y < 187 THEN
                POKE ((y + o.Y) * 320&) + Buffset& + (o.X + x), o.Colr
            END IF
           
            END IF
           
            DEF SEG
                                                        
       
        NEXT
    NEXT

    PUT (0, 0), Buffer, PSET                            ' PUT that muthafucka!

    ERASE Buffer                                        ' Temporarily free up
                                                        ' the MEM...
   
END SUB

SUB Scroll.Print (Letter$, Left.X, Right.X, Text.Y)

    REDIM scrolly(2075)

    Alpha$ = "ABCDEFGHIJKLMNOPQRSTUVWXYZ" + CHR$(255)   ' Allowed letters,
    Numeric$ = "0123456789"                             ' numbers,
    Punctuation$ = ".,'!?:;@&" + CHR$(34) + "-_()"        ' and punctuation.
      
    Valid = 1                                           ' Assume our char is
                                                        ' in the font...
  
    IF INSTR(Alpha$, Letter$) THEN                      ' We've got a letter.
        Text.Letter = ASC(Letter$) - 65                 ' Which letter?
        Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))' Set the offset
        Char.Width = 11                                 ' Set the letter width
  
    ELSEIF INSTR(Numeric$, Letter$) THEN                ' We've got a number.
        Text.Letter = ASC(Letter$) - 22                 ' Same as above...
        Offset& = VARPTR(Font((Text.Letter * fEpi) + 2)) ' And this...
        Char.Width = 11                                 ' Ditto.

    ELSEIF INSTR(Punctuation$, Letter$) THEN            ' Damn punctuation
        SELECT CASE ASC(Letter$)                        ' Find out which one
            CASE 33             ' !
                Text.Letter = 39
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 3
            CASE 34             ' "
                Text.Letter = 45
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 7
            CASE 38             ' &
                Text.Letter = 44
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 11
            CASE 39             ' '
                Text.Letter = 38
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 3
            CASE 40             ' (
                Text.Letter = 48
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 5
            CASE 41             ' )
                Text.Letter = 49
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 5
            CASE 44             ' ,
                Text.Letter = 37
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 3
            CASE 45             ' -
                Text.Letter = 46
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 11
            CASE 46             ' .
                Text.Letter = 36
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 3
            CASE 58             ' :
                Text.Letter = 41
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 3
            CASE 59             ' ;
                Text.Letter = 42
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 3
            CASE 63             ' ?
                Text.Letter = 40
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 11
            CASE 64             ' @
                Text.Letter = 43
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 11
            CASE 95             ' _
                Text.Letter = 47
                Offset& = VARPTR(Font((Text.Letter * fEpi) + 2))
                Char.Width = 11
        END SELECT
    ELSE
        Valid = 0
        Char.Width = 11
    END IF
  
    IF Valid = 1 AND Char.Line < Char.Width THEN
        FOR y& = 0 TO 12
            DEF SEG = VARSEG(Font(Text.Letter * fEpi))
                Colr = PEEK((y& * 11) + Offset& + Char.Line)
            DEF SEG = &HA000
                POKE ((y& + Text.Y) * 320&) + Right.X, Colr
            DEF SEG
        NEXT
        GET (Left.X + 1, Text.Y)-(Right.X, Text.Y + 12), scrolly
        PUT (Left.X, Text.Y), scrolly, PSET
    ELSE
        FOR y& = 0 TO 12
            DEF SEG = &HA000
                POKE ((y& + Text.Y) * 320&) + Right.X, 0
            DEF SEG
        NEXT
        GET (Left.X + 1, Text.Y)-(Right.X, Text.Y + 12), scrolly
        PUT (Left.X, Text.Y), scrolly, PSET
    END IF

END SUB

