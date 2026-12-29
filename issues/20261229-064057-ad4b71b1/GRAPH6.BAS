'  This Program was made by Bryce Hutchings
'  My web page is at:
'                   http://www.geocities.com/ResearchTriangle/Lab/1703
DECLARE SUB pcxload (file$)
DECLARE SUB winter ()
DECLARE SUB fire ()
DECLARE SUB mainfire ()
DECLARE SUB COPYRGB ()
DECLARE SUB cUBE ()
DECLARE SUB load (file$)
DECLARE SUB putrgb ()
DECLARE SUB STARS ()
DECLARE SUB title ()
DECLARE SUB wavey (a$, Y1%, am!)
DECLARE SUB credits ()
DECLARE SUB fade ()
DECLARE SUB doer ()
DECLARE SUB smooth (x1%, Y1%, x2%, y2%)
DECLARE SUB sprint (text$, x1%, Y1%, am!)
DECLARE SUB playit (filename$)
DECLARE SUB play2 ()
DECLARE SUB Starter ()
DIM SHARED R(256)
DIM SHARED G(256)
DIM SHARED b(256)
DIM SHARED tippie(800)
DIM SHARED box2(100)
DIM SHARED rgb2 AS STRING * 3
DIM SHARED fire2(3000)
CLS
SCREEN 13

COPYRGB
DO
title

pcxload "3dDome.pcx"

LOCATE 23, 25: COLOR 120: PRINT "Press any key"
DO

LOOP WHILE INKEY$ = ""

FOR a = 0 TO 64: fade: : FOR b = 0 TO 5000: NEXT: NEXT
CLS
putrgb

wavey "The first graphics demo", 100, 10
CLS
putrgb

wavey "Ever created", 100, 10
CLS
putrgb

wavey "By Bryce Hutchings", 100, 10
CLS

load "00000011.bmp"
cUBE
CLS
putrgb

STARS
CLS
putrgb

fire
CLS
putrgb

winter
CLS
putrgb

wavey "Look around for newer versions of this", 100, 10
CLS
putrgb

wavey "Bye Bye...", 100, 20
CLS

LOOP
SCREEN 0: WIDTH 80

SUB bmpload (file$)
DIM BYTE AS STRING * 1
DIM rgb AS STRING * 3
DIM biggo AS STRING * 320
DIM byte2 AS STRING * 2
OPEN file$ FOR BINARY AS 1

GET 1, 29, BYTE
IF ASC(BYTE) <> 8 THEN PRINT "Not an 8 bit image": END

GET 1, 31, BYTE
IF ASC(BYTE) > 0 THEN PRINT "This is a compressed BMP": END

GET 1, 19, byte2
xsize = CVI(byte2)

GET 1, 23, byte2
ysize = CVI(byte2)

FOR i% = 0 TO 4
    GET #1, 55 + i% * 4, rgb
            OUT &H3C8, i% + 20                            ' set color
            OUT &H3C9, INT((ASC(MID$(rgb, 3, 1))) / 4.3)  'red
            OUT &H3C9, INT((ASC(MID$(rgb, 2, 1))) / 4.3)  'green
            OUT &H3C9, INT((ASC(MID$(rgb, 1, 1))) / 4.3)  'blue
    
NEXT

x% = 0
IF ysize > 200 THEN ysize = 200
y% = ysize - 1
IF xsize < 320 THEN x1% = ABS(200 / 2 - 160)

FOR lin# = 1079 TO LOF(1) STEP 320
    GET 1, lin#, biggo
        IF y% < 0 THEN 5
        FOR strt% = 1 TO 320
            PSET (x% + 110, y% + 25), ASC(MID$(biggo, strt%, 1)) + 20
            PSET (x% + 110, y% + 125), ASC(MID$(biggo, strt%, 1)) + 20
            PSET (x% + 15, y% + 75), ASC(MID$(biggo, strt%, 1)) + 20
            PSET (x% + 210, y% + 75), ASC(MID$(biggo, strt%, 1)) + 20
            x% = x% + 1
            IF x% > xsize - 1 THEN x% = 0: y% = y% - 1:    '***********
        NEXT
NEXT
5

END SUB

SUB COPYRGB
  FOR a% = 0 TO 255
          OUT &H3C7, a%
            R(a%) = INP(&H3C9)
            G(a%) = INP(&H3C9)
            b(a%) = INP(&H3C9)
    
  NEXT a%
END SUB

SUB credits
DIM rgb AS STRING * 3
DIM XSIZE1 AS STRING * 1
DIM YSIZE1 AS STRING * 1
DIM YSIZE2 AS STRING * 1
DIM XSIZE2 AS STRING * 1
DIM block(11000)
DIM biggo AS STRING * 320

CLOSE 1
CLOSE 2

OPEN "credits.bmp" FOR BINARY AS 1
OPEN "side.bmp" FOR BINARY AS 2

FOR i% = 0 TO 255
            OUT &H3C8, i%
            OUT &H3C9, 0
            OUT &H3C9, 0
            OUT &H3C9, 0
    
NEXT


 
y% = 199
x% = 0
x1% = 319
Y1% = 199
am = 1079
FOR lin# = am TO LOF(1) STEP 320
    GET 2, lin#, biggo
        IF y% < 0 THEN 4
        FOR strt% = 1 TO 320
            PSET (x%, y%), ASC(MID$(biggo, strt%, 1)) + 212
            PSET (x1% + 1, Y1%), ASC(MID$(biggo, strt%, 1)) + 212
            x1% = x1% - 1
            x% = x% + 1
            IF x% > 59 THEN x% = 0: y% = y% - 1:
            IF x1% < 260 THEN x1% = 319: Y1% = Y1% - 1
        NEXT
NEXT
4

FOR i% = 0 TO 212
    GET #1, 55 + i% * 4, rgb
            OUT &H3C8, i%
            OUT &H3C9, INT((ASC(MID$(rgb, 3, 1))) / 4.3)  'red
            OUT &H3C9, INT((ASC(MID$(rgb, 2, 1))) / 4.3)  'green
            OUT &H3C9, INT((ASC(MID$(rgb, 1, 1))) / 4.3)  'blue
    
NEXT

FOR i% = 0 TO 16
    GET #2, 55 + i% * 4, rgb
            OUT &H3C8, i% + 212
            OUT &H3C9, INT((ASC(MID$(rgb, 3, 1))) / 4.3)  'red
            OUT &H3C9, INT((ASC(MID$(rgb, 2, 1))) / 4.3)  'green
            OUT &H3C9, INT((ASC(MID$(rgb, 1, 1))) / 4.3)  'blue
NEXT

 
y% = 0
x% = 0
am = 1079
FOR lin# = am TO LOF(1) STEP 320
    GET 1, lin#, biggo
        IF y% < 0 THEN 3
        FOR strt% = 1 TO 320
            PSET (x% + 60, y%), ASC(MID$(biggo, strt%, 1))
            x% = x% + 1
            IF x% > 199 THEN x% = 0: GET (60, 0)-(260, 198), block: PUT (60, 1), block, PSET:
        NEXT
NEXT
3
FOR a% = 0 TO 200
GET (60, 0)-(260, 198), block: PUT (60, 1), block, PSET

NEXT
CLOSE 1
FOR a = 0 TO 64
    fade
    FOR b = 0 TO 2000: NEXT
    
NEXT
CLOSE 2
END SUB

SUB cUBE
  DIM block(4000)

  DIM x(7), y(7), z(7), nx(7), ny(7), nz(7), ox(7), oy(7), sx(7), sy(7)

  stretch = 150
  distance = 1
  velocity = .05

  x(0) = -25: x(1) = 25: x(2) = 25: x(3) = -25: x(4) = -25: x(5) = 25: x(6) = 25: x(7) = -25
  y(0) = 25: y(1) = 25: y(2) = -25: y(3) = -25: y(4) = 25: y(5) = 25: y(6) = -25: y(7) = -25
  z(0) = 25: z(1) = 25: z(2) = 25: z(3) = 25: z(4) = -25: z(5) = -25: z(6) = -25: z(7) = -25

  abc = 1
  FOR a = 0 TO 7
    nx(a) = x(a)
    ny(a) = y(a)
    nz(a) = z(a)
  NEXT a

  TIME$ = "00:00:03"
  cnt = 0
 
  GET (98, 37)-(222, 162), block
 
  DO

    IF distance <= 200 AND turnon = 0 THEN distance = distance + 1

    IF cnt >= 15 THEN turnon = 1
    IF turnon = 1 THEN distance = distance - 1

    IF TIME$ > "00:00:03" THEN
      DO
        xyz = INT(RND * 4) + 1
        IF xyz = 1 AND xon = 0 THEN xon = 1: xyz = 0
        IF xyz = 1 AND xon = 1 THEN xon = 0: xyz = 0
        IF xyz = 2 AND yon = 0 THEN yon = 1: xyz = 0
        IF xyz = 2 AND yon = 1 THEN yon = 0: xyz = 0
        IF xyz = 3 AND zon = 0 THEN zon = 1: xyz = 0
        IF xyz = 3 AND zon = 1 THEN zon = 0: xyz = 0
        IF xyz = 4 THEN velocity = velocity * -1
        TIME$ = "00:00:00"
        cnt = cnt + 2
        LOOP UNTIL xon = 1 OR yon = 1 OR zon = 1
    END IF

    FOR a = 0 TO 7
      sx(a) = distance * (nx(a) / (nz(a) - stretch))
      sy(a) = distance * (ny(a) / (nz(a) - stretch))
    NEXT a

    WAIT &H3DA, 8
    PUT (98, 37), block, PSET
   
    COLOR distance / 27 + 70
    sx(0) = sx(0) + 160: sx(1) = sx(1) + 160: sx(2) = sx(2) + 160: sx(3) = sx(3) + 160: sx(4) = sx(4) + 160: sx(5) = sx(5) + 160: sx(6) = sx(6) + 160: sx(7) = sx(7) + 160
    sy(0) = sy(0) + 100: sy(1) = sy(1) + 100: sy(2) = sy(2) + 100: sy(3) = sy(3) + 100: sy(4) = sy(4) + 100: sy(5) = sy(5) + 100: sy(6) = sy(6) + 100: sy(7) = sy(7) + 100
   
    LINE (sx(0), sy(0))-(sx(1), sy(1))
    LINE -(sx(2), sy(2))
    LINE -(sx(3), sy(3))
    LINE -(sx(0), sy(0))
    LINE (sx(4), sy(4))-(sx(5), sy(5))
    LINE -(sx(6), sy(6))
    LINE -(sx(7), sy(7))
    LINE -(sx(4), sy(4))
    LINE (sx(0), sy(0))-(sx(4), sy(4))
    LINE (sx(1), sy(1))-(sx(5), sy(5))
    LINE (sx(2), sy(2))-(sx(6), sy(6))
    LINE (sx(3), sy(3))-(sx(7), sy(7))

    IF xon = 1 THEN
      FOR a = 0 TO 7
        ny(a) = y(a) * COS(velocity) - z(a) * SIN(velocity)
        nz(a) = y(a) * SIN(velocity) + z(a) * COS(velocity)
      NEXT a
      GOSUB Switch
    END IF

    IF yon = 1 THEN
      FOR a = 0 TO 7
        nx(a) = z(a) * SIN(velocity) + x(a) * COS(velocity)
        nz(a) = z(a) * COS(velocity) - x(a) * SIN(velocity)
      NEXT a
      GOSUB Switch
    END IF

    IF zon = 1 THEN
      FOR a = 0 TO 7
        nx(a) = x(a) * COS(velocity) - y(a) * SIN(velocity)
        ny(a) = y(a) * COS(velocity) + x(a) * SIN(velocity)
      NEXT a
      GOSUB Switch
    END IF

    FOR a = 0 TO 7
      ox(a) = sx(a)
      oy(a) = sy(a)
    NEXT a
   
    doer
    
  LOOP UNTIL distance = 0

  GOTO Here

Switch:

  FOR a = 0 TO 7
    x(a) = nx(a)
    y(a) = ny(a)
    z(a) = nz(a)
  NEXT a

  RETURN

Here:
PUT (98, 37), block, PSET

FOR a = 0 TO 64
    fade
    FOR b = 0 TO 5000: NEXT
    
NEXT
END SUB

SUB doer
  FOR a% = 1 TO 255
          OUT &H3C7, a%
            R% = INP(&H3C9)
            G% = INP(&H3C9)
            b% = INP(&H3C9)
                IF a% > 1 THEN OUT &H3C8, a% - 1
                IF a% = 1 THEN OUT &H3C8, 255
          OUT &H3C9, R%
          OUT &H3C9, G%
          OUT &H3C9, b%
  NEXT a%
END SUB

SUB fade
  FOR a% = 0 TO 255
          OUT &H3C7, a%
            R% = INP(&H3C9)
            G% = INP(&H3C9)
            b% = INP(&H3C9)
  IF b% - 1 < 2 THEN b% = 2
  IF G% - 1 < 2 THEN G% = 2
  IF R% - 1 < 2 THEN R% = 2
  OUT &H3C8, a%
  OUT &H3C9, R% - 2: OUT &H3C9, G% - 2: OUT &H3C9, b% - 2
  NEXT a%

END SUB

SUB fire

OPEN "fire.pal" FOR BINARY AS 1

FOR l% = 1 TO 768 STEP 3
    GET 1, l%, rgb2
    PALETTE l% / 3, 65536 * ASC(MID$(rgb2, 3, 1)) + 256 * ASC(MID$(rgb2, 2, 1)) + ASC(MID$(rgb2, 1, 1))
NEXT
  
COLOR 32
LOCATE 5, 17: PRINT "F";
COLOR 36
LOCATE 5, 18: PRINT "I";
COLOR 40
LOCATE 5, 19: PRINT "R";
COLOR 44
LOCATE 5, 20: PRINT "E";
COLOR 48
LOCATE 5, 21: PRINT "!";
COLOR 52
LOCATE 5, 22: PRINT "!";
COLOR 56
LOCATE 5, 23: PRINT "!";
COLOR 60
LOCATE 5, 24: PRINT "!";


FOR asd% = 0 TO 132
    mainfire
    FOR y% = 5 TO 31
        FOR x% = 128 TO 190
        a% = POINT(x%, y% + 1) - INT(3 * RND)
        IF a% >= 0 THEN PSET (x%, y%), a%
        NEXT
    NEXT

    FOR y% = 5 TO 31
        FOR x% = 128 TO 190
        clr% = POINT(x%, y%) + POINT(x% + 1, y%) + POINT(x% + 1, y% + 1) + POINT(x% + 1, y% - 1) + POINT(x%, y% + 1) + POINT(x%, y% - 1) + POINT(x% - 1, y%) + POINT(x% - 1, y% - 1) + POINT(x% - 1, y% + 1)
        clr% = clr% / 9
        IF clr% > 0 AND clr% < 64 THEN PSET (x%, y%), clr%
        NEXT
    
    NEXT
IF asd% > 100 THEN fade: fade:
NEXT

END SUB

SUB load (file$)
DIM rgb AS STRING * 3
DIM XSIZE1 AS STRING * 1
DIM YSIZE1 AS STRING * 1
DIM YSIZE2 AS STRING * 1
DIM XSIZE2 AS STRING * 1
DIM biggo AS STRING * 320

SCREEN 13
OPEN file$ FOR BINARY AS 1

FOR i% = 0 TO 255
    GET #1, 55 + i% * 4, rgb
            OUT &H3C8, i%                                 ' set color
            OUT &H3C9, INT((ASC(MID$(rgb, 3, 1))) / 4.3)  'red
            OUT &H3C9, INT((ASC(MID$(rgb, 2, 1))) / 4.3)  'green
            OUT &H3C9, INT((ASC(MID$(rgb, 1, 1))) / 4.3)  'blue
    
NEXT

  GET 1, 19, XSIZE1: GET 1, 20, XSIZE2: GET 1, 23, YSIZE1: GET 1, 24, YSIZE2
  xsize = ASC(XSIZE1) + (256 * ASC(XSIZE2))
  ysize = ASC(YSIZE1) + (256 * ASC(YSIZE2))

IF ysize > 199 THEN y% = 199 ELSE y% = ysize
x% = 0
am = 1079

FOR lin# = am TO LOF(1) STEP 320
    GET 1, lin#, biggo
        IF y < 0 THEN 1
        FOR strt% = 1 TO 320
            a% = ASC(MID$(biggo, strt%, 1))
            LINE (x%, y%)-(x%, 0), a%
            x% = x% + 1
            IF x% > 319 THEN x% = 0: y% = y% - 1:
        NEXT
NEXT
1

FOR i% = 0 TO 255
    GET #1, 55 + i% * 4, rgb
            OUT &H3C8, i%                                 ' set color
            OUT &H3C9, INT((ASC(MID$(rgb, 3, 1))) / 4.3)  'red
            OUT &H3C9, INT((ASC(MID$(rgb, 2, 1))) / 4.3)  'green
            OUT &H3C9, INT((ASC(MID$(rgb, 1, 1))) / 4.3)  'blue
    
NEXT
CLOSE 1
END SUB

SUB mainfire
    FOR x% = 20 TO 50
        a% = INT(63 * RND) + 30
        IF a% > 63 THEN a% = 63
        PSET (x%, 199), a%
    NEXT

    FOR y% = 155 TO 198
        FOR x% = 20 TO 50
        a% = POINT(x%, y% + 1) - INT(3 * RND)
        IF a% >= 0 THEN PSET (x%, y%), a%
        NEXT
    NEXT
  
    FOR y% = 155 TO 198
        FOR x% = 20 TO 50
        clr% = POINT(x%, y%) + POINT(x% + 1, y%) + POINT(x% + 1, y% + 1) + POINT(x% + 1, y% - 1) + POINT(x%, y% + 1) + POINT(x%, y% - 1) + POINT(x% - 1, y%) + POINT(x% - 1, y% - 1) + POINT(x% - 1, y% + 1)
        clr% = clr% / 9
        IF clr% > 0 AND clr% < 64 THEN PSET (x%, y%), clr%
        NEXT
    NEXT

    GET (20, 155)-(50, 199), fire2
    PUT (270, 155), fire2, PSET
END SUB

SUB pcxload (file$)
DIM onebyte AS STRING * 1
DIM rgb AS STRING * 3
OPEN file$ FOR BINARY AS 1

clr% = 1
FOR l = (LOF(1) - 764) TO LOF(1) STEP 3
    GET 1, l, rgb
    OUT &H3C8, clr%
    OUT &H3C9, INT((ASC(MID$(rgb, 1, 1))) / 4.1)
    OUT &H3C9, INT((ASC(MID$(rgb, 2, 1))) / 4.1)
    OUT &H3C9, INT((ASC(MID$(rgb, 3, 1))) / 4.1)
    clr% = clr% + 1
    
NEXT

FOR a = 129 TO LOF(1) - 769
      GET 1, a, onebyte
      OneByte0% = ASC(onebyte)
      IF OneByte0% < 192 THEN
            LINE (x%, y%)-(x%, 199), OneByte0%
            x% = x% + 1
            IF x% > 319 THEN x% = 0: y% = y% + 1:
      ELSE
            a = a + 1
            GET 1, a, onebyte
            OneByte1% = ASC(onebyte)
            FOR z% = 1 TO (OneByte0% - 192)
                  LINE (x%, y%)-(x%, 199), OneByte1%
                  x% = x% + 1
                  IF x% > 319 THEN x% = 0: y% = y% + 1:
            NEXT
      END IF
NEXT

CLOSE 1
END SUB

SUB putrgb
FOR a% = 0 TO 255
OUT &H3C8, a%
OUT &H3C9, R(a%)
OUT &H3C9, G(a%)
OUT &H3C9, b(a%)

NEXT
END SUB

SUB slow (l)
FOR a = 0 TO l

NEXT
END SUB

SUB smooth (x1%, Y1%, x2%, y2%)
FOR y% = Y1% TO y2%
    FOR x% = x1% TO x2%
    clr% = POINT(x%, y%) + POINT(x% + 1, y%) + POINT(x% - 1, y%) + POINT(x%, y% + 1) + POINT(x%, y% - 1)
    clr% = clr% / 5
    PSET (x%, y%), clr%
    NEXT

NEXT

END SUB

SUB sprint (text$, x1%, Y1%, am)

LOCATE 1, 1: PRINT text$

FOR y% = 0 TO 8
    FOR x% = 0 TO LEN(text$) * 8
    a$ = a$ + CHR$(POINT(x%, y%))
    PSET (x%, y%), 0
    NEXT

NEXT

FOR l = 1 TO LEN(a$)
    a% = ASC(MID$(a$, l, 1))
    IF a% > 0 THEN LINE (x + x1%, y + Y1%)-(x + x1% + am, y + Y1% + am), a%, BF
    x = x + am
    IF x > LEN(text$) * 8 * am THEN x = 0: y = y + am:
NEXT

END SUB

SUB STARS
DIM size(100)
DIM STAR2(100)
DIM clr(100)
SCREEN 13
RANDOMIZE TIMER

DIM BYTE AS STRING * 1
DIM rgb AS STRING * 3
DIM biggo AS STRING * 320
DIM byte2 AS STRING * 2
OPEN "FRONT.BMP" FOR BINARY AS 1

GET 1, 29, BYTE
IF ASC(BYTE) <> 8 THEN PRINT "Not an 8 bit image": END

GET 1, 31, BYTE
IF ASC(BYTE) > 0 THEN PRINT "This is a compressed BMP": END

GET 1, 19, byte2
xsize = CVI(byte2)

GET 1, 23, byte2
ysize = CVI(byte2)

FOR i% = 0 TO 4
    GET #1, 55 + i% * 4, rgb
            OUT &H3C8, i% + 20                            ' set color
            OUT &H3C9, INT((ASC(MID$(rgb, 3, 1))) / 4.3)  'red
            OUT &H3C9, INT((ASC(MID$(rgb, 2, 1))) / 4.3)  'green
            OUT &H3C9, INT((ASC(MID$(rgb, 1, 1))) / 4.3)  'blue
NEXT

x% = 0
IF ysize > 200 THEN ysize = 200
y% = ysize - 1
IF xsize < 320 THEN x1% = ABS(200 / 2 - 160)

FOR lin# = 1079 TO LOF(1) STEP 320
    GET 1, lin#, biggo
        IF y% < 0 THEN 2
        FOR strt% = 1 TO 320
            PSET (x% + 110, y% + 25), ASC(MID$(biggo, strt%, 1)) + 20
            PSET (x% + 110, y% + 125), ASC(MID$(biggo, strt%, 1)) + 20
            PSET (x% + 15, y% + 75), ASC(MID$(biggo, strt%, 1)) + 20
            PSET (x% + 210, y% + 75), ASC(MID$(biggo, strt%, 1)) + 20
            x% = x% + 1
            IF x% > xsize - 1 THEN x% = 0: y% = y% - 1
        NEXT
NEXT
2

CLOSE 1

FOR gr% = 5 TO 19
    PALETTE gr%, 65536 * ((gr% - 4) * 4) + 256 * ((gr% - 4) * 4) + ((gr% - 4) * 4)
    
NEXT

FOR STAR2% = 1 TO 100
    size(STAR2%) = INT(200 * RND)
    STAR2(STAR2%) = INT(360 * RND)
    x% = COS((STAR2(STAR2%)) * 3.14593 / 180) * size(STAR2%) + 160
    y% = SIN((STAR2(STAR2%)) * 3.14593 / 180) * size(STAR2%) + 100
    clr(start2%) = POINT(x%, y%)
NEXT
     
FOR b% = 0 TO 1064
        FOR STAR1% = 0 TO 100
        x% = COS((STAR2(STAR1%)) * 3.14593 / 180) * size(STAR1%) + 160
        y% = SIN((STAR2(STAR1%)) * 3.14593 / 180) * size(STAR1%) + 100
         
            IF clr(STAR1%) > 18 THEN PSET (x%, y%), clr(STAR1%) ELSE PSET (x%, y%), 0
         
            STAR2(STAR1%) = STAR2(STAR1%) + .6
            size(STAR1%) = size(STAR1%) + .6
        x% = COS((STAR2(STAR1%)) * 3.14593 / 180) * size(STAR1%) + 160
        y% = SIN((STAR2(STAR1%)) * 3.14593 / 180) * size(STAR1%) + 100
            clr(STAR1%) = POINT(x%, y%)
            PSET (x%, y%), size(STAR1%) / 12.5 + 5
            IF x% < 0 OR y% < 0 AND x% > 319 OR y% > 199 THEN STAR2(STAR1%) = INT(360 * RND): size(STAR1%) = 0
        NEXT
IF b% > 1000 THEN fade

NEXT

END SUB

SUB title
7
FOR clr% = 0 TO 63
   OUT &H3C8, clr%
   OUT &H3C9, 0
   OUT &H3C9, 0
   OUT &H3C9, 0

NEXT

FOR clr% = 64 TO 127
   OUT &H3C8, clr%
   OUT &H3C9, 0
   OUT &H3C9, clr%
   OUT &H3C9, 0

NEXT

COLOR 127: PRINT "                Loading...."

FOR y% = 10 TO 199
    FOR x% = 0 TO 319
    z% = INT(2 * RND)
    IF z% = 0 THEN PSET (x%, y%), 63
    NEXT
NEXT

COLOR 1: sprint "3D Dome", 50, 30, 4

FOR m% = 0 TO 3
smooth 0, 10, 319, 199
NEXT

COLOR 1: sprint "Run Demo", 100, 70, 2
COLOR 1: sprint "Show Credits", 100, 100, 2
COLOR 1: sprint "Exit", 100, 130, 2

smooth 90, 65, 290, 150

LINE (0, 0)-(319, 10), 0, BF
COLOR 0
FOR clr% = 0 TO 63
   OUT &H3C8, clr%
   OUT &H3C9, clr%
   OUT &H3C9, 0
   OUT &H3C9, 0

NEXT



GOSUB 20
DO
a$ = INKEY$
    IF a$ = CHR$(0) + CHR$(80) AND loc2 = 2 THEN loc2 = 0: PUT (100, 130), box2, PSET: GOSUB 20: GOTO 6
    IF a$ = CHR$(0) + CHR$(80) AND loc2 = 1 THEN loc2 = 2: PUT (100, 100), box2, PSET: GOSUB Leave: : GOTO 6
    IF a$ = CHR$(0) + CHR$(80) AND loc2 = 0 THEN loc2 = 1: PUT (100, 68), box2, PSET: GOSUB credits: : GOTO 6

    IF a$ = CHR$(0) + CHR$(72) AND loc2 = 0 THEN loc2 = 2: PUT (100, 68), box2, PSET: GOSUB Leave: : GOTO 6
    IF a$ = CHR$(0) + CHR$(72) AND loc2 = 2 THEN loc2 = 1: PUT (100, 130), box2, PSET: GOSUB credits: : GOTO 6
    IF a$ = CHR$(0) + CHR$(72) AND loc2 = 1 THEN loc2 = 0: PUT (100, 100), box2, PSET: GOSUB 20: GOTO 6
    
6
    IF loc2 = 2 AND a$ = CHR$(13) THEN
        Y1 = 199
        FOR y = 0 TO 98 STEP .1
        LINE (0, y)-(319, y), 0
        LINE (0, Y1)-(319, Y1), 0
        Y1 = Y1 - .1
        NEXT
       
        Y1 = 319
        FOR y = 0 TO 157 STEP .1
        LINE (y, 0)-(y, 199), 0
        LINE (Y1, 0)-(Y1, 199), 0
        Y1 = Y1 - .1
        NEXT
   
        FOR a% = 0 TO 64
            fade
            FOR b = 0 TO 10000: NEXT
        NEXT
        END
    END IF
   
    IF loc2 = 1 AND a$ = CHR$(13) THEN CLS : credits: CLS : loc2 = 0: GOTO 7
    IF loc2 = 0 AND a$ = CHR$(13) THEN CLS : EXIT SUB
    
LOOP

20
GET (100, 68)-(115, 85), box2
FOR y% = 68 TO 85
    FOR x% = 100 TO 115
        PSET (x%, y%), POINT(x%, y%) + 63
    NEXT
NEXT
RETURN

credits:
GET (100, 100)-(115, 115), box2
FOR y% = 100 TO 115
    FOR x% = 100 TO 115
        PSET (x%, y%), POINT(x%, y%) + 63
    NEXT
NEXT
RETURN

Leave:
GET (100, 130)-(115, 145), box2
FOR y% = 130 TO 145
    FOR x% = 100 TO 115
        PSET (x%, y%), POINT(x%, y%) + 63
    NEXT
NEXT
RETURN

END SUB

SUB wavey (a$, Y1%, am)
DIM byte1(40)

x1 = 6
size = 10
clr = 31
DO
        FOR x% = 0 TO LEN(a$) - 1
            COLOR INT(clr): LOCATE 2, 1: PRINT MID$(a$, x% + 1, 1)
            GET (0, 6)-(8, 17), byte1
            y% = SIN((angle + (x% * am)) * 3.14593 / 180) * size + Y1%
            PUT (x% * 8 + ABS((LEN(a$) * 8) / 2 - 160), y%), byte1, PSET
        NEXT
        size = size + .05
        angle = angle + 1
        IF angle > 360 THEN angle = 0
a% = a% + 1
'IF a% > 1000 THEN FADE
clr = clr - .014

LOOP WHILE a% < 1064


END SUB

SUB winter
DIM x(100)
DIM y(100)
DIM wnd(100)
DIM clr(100)
DIM bk(100)
RANDOMIZE TIMER
CLOSE 1
pcxload "winter2.pcx"
PALETTE 189, 65536 * 63 + 256 * 63 + 63
PALETTE 190, 65536 * 63 + 256 * 63 + 63
FOR pix% = 0 TO 100
12
    x(pix%) = INT(319 * RND)
    y(pix%) = INT(140 * RND)
    wnd(pix%) = 1 * RND - .5
    clr(pix%) = POINT(x(pix%), y(pix%))
    bk(pix%) = INT(3 * RND)
    IF clr(pix%) > 0 THEN 12
NEXT

FOR b% = 0 TO 1500
    FOR pix% = 0 TO 100
13
        PSET (x(pix%), y(pix%)), clr(pix%)
        IF y(pix%) > 160 THEN y(pix%) = 0
        IF x(pix%) < 0 OR x(pix%) > 319 THEN
14
            x(pix%) = INT(319 * RND)
            y(pix%) = 0
            wnd(pix%) = 1 * RND - .5
            clr(pix%) = POINT(x(pix%), y(pix%))
            bk(pix%) = INT(2 * RND)
            IF clr(pix%) > 0 THEN 14
        END IF
      
        y(pix%) = y(pix%) + .5
        x(pix%) = x(pix%) + wnd(pix%)
        clr(pix%) = POINT(x(pix%), y(pix%))
        IF clr(pix%) = 189 THEN 13
        IF bk(pix%) = 1 AND POINT(x(pix%), y(pix%)) = 0 THEN PSET (x(pix%), y(pix%)), 189
        IF bk(pix%) = 2 AND POINT(x(pix%), y(pix%)) = 0 THEN PSET (x(pix%), y(pix%)), 189
        IF bk(pix%) = 0 THEN PSET (x(pix%), y(pix%)), 189
    NEXT
IF b% > (1500 - 64) THEN fade

NEXT

END SUB

