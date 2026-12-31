DECLARE SUB MUSICSELECT ()
DECLARE SUB BRIGFATALPUNCH ()
DECLARE SUB DIEPS ()
DECLARE SUB DIEPKM ()
DECLARE SUB DUNGEON ()
DECLARE SUB DIEB ()
DECLARE SUB DIEJ ()
DECLARE SUB DIEKM ()
DECLARE SUB RESETV (V!)
DECLARE SUB BRIDGE ()
DECLARE SUB LIFEP (LP!)
DECLARE SUB DIEP ()
DECLARE SUB DIES ()
DECLARE SUB LIFEO (LO!)
DECLARE SUB STATS ()
DECLARE SUB FOREST ()
DECLARE SUB CONTROLS ()
DECLARE SUB SPACEBAR ()
DECLARE SUB INSTRUCTIONS ()
DECLARE SUB QUIT ()
DECLARE SUB MENU ()
DECLARE SUB ENDING ()
DECLARE SUB THRONEROOM ()
DECLARE SUB CENTER (L!, C$)
DECLARE SUB DIEPB ()
DECLARE SUB DIEPJ ()
SCREEN 7, , , 1
CLS
' DRAWS THE M:
LINE (40, 5)-(38, 50), 4
LINE (40, 5)-(50, 50), 4
LINE (50, 50)-(60, 5), 4
LINE (60, 5)-(62, 50), 4
' DRAWS THE O:
LINE (80, 5)-(70, 28), 4
LINE (80, 5)-(90, 28), 4
LINE (70, 28)-(80, 50), 4
LINE (90, 28)-(80, 50), 4
' DRAWS THE R:
LINE (100, 5)-(100, 50), 4
LINE (100, 5)-(110, 20), 4
LINE (110, 20)-(100, 30), 4
LINE (100, 30)-(110, 50), 4
' DRAWS THE T:
LINE (120, 5)-(140, 5), 4
LINE (130, 5)-(130, 50), 4
' DRAWS THE A:
LINE (160, 5)-(150, 50), 4
LINE (160, 5)-(170, 50), 4
LINE (155, 30)-(165, 30), 4
' DRAWS THE L:
LINE (180, 5)-(180, 50), 4
LINE (180, 50)-(190, 50), 4
DIM M(1000)
GET (37, 4)-(191, 51), M
CLS
' DRAWS THE S:
LINE (25, 5)-(5, 20), 4
LINE (5, 20)-(25, 35), 4
LINE (25, 35)-(5, 50), 4
' DRAWS THE T:
LINE (35, 5)-(55, 5), 4
LINE (45, 5)-(45, 50), 4
' DRAWS THE I:
LINE (65, 5)-(85, 5), 4
LINE (75, 5)-(75, 50), 4
LINE (65, 50)-(85, 50), 4
' DRAWS THE C:
LINE (95, 22)-(115, 5), 4
LINE (95, 22)-(115, 50), 4
' DRAWS THE K:
LINE (125, 5)-(125, 50), 4
LINE (145, 5)-(125, 26), 4
LINE (125, 26)-(145, 50), 4
' DRAWS THE B:
LINE (155, 5)-(155, 50), 4
LINE (155, 5)-(175, 15), 4
LINE (175, 15)-(155, 26), 4
LINE (155, 26)-(175, 37), 4
LINE (175, 37)-(155, 50), 4
' DRAWS THE A:
LINE (190, 5)-(180, 50), 4
LINE (190, 5)-(200, 50), 4
LINE (185, 30)-(195, 30), 4
' DRAWS THE T:
LINE (210, 5)-(230, 5), 4
LINE (220, 5)-(220, 50), 4
DIM SHARED S1(1500)
GET (4, 4)-(231, 51), S1
CLS
CIRCLE (10, 11), 2, 4
LINE (10, 13)-(10, 16), 4
LINE (10, 16)-(8, 20), 4
LINE (10, 16)-(12, 20), 4
LINE (10, 15)-(8, 15), 4
LINE (10, 15)-(12, 15), 4
DIM SHARED TMANS(50)
GET (7, 8)-(13, 21), TMANS
CLS
COLOR 4
PRINT "SDM PRODUCTIONS PRESENTS:"
DIM SDM(300)
GET (0, 0)-(195, 8), SDM
CLS
DIM ETMANS(50)
GET (7, 8)-(13, 21), ETMANS
SCREEN 7, , , 0
CLS
CIRCLE (150, 100), 50, 4
LINE (175, 63)-(125, 137), 4
PAINT (145, 100), 4, 4
FOR X = 1 TO 60
PUT (X, 100), SDM, PSET
PUT (120 - X, 100), SDM, PSET
NEXT
PLAY "T255O1B64A64G64F64E64D64C64>B64A64G64F64E64D64C64"
SLEEP 3
CLS
FOR X = 1 TO 30
PUT (20, X), M, PSET
NEXT
PLAY "T255O1B64A64G64F64E64D64C64"
FOR X = 1 TO 30
PUT (50, 130 - X), S1, PSET
NEXT
PLAY "T255O1B64A64G64F64E64D64C64"
COLOR 4
PLAY "P2"
PLAY "T255G32F32E32D32C32"
FOR X = 1 TO 153
PSET (X + 20, 85)
NEXT
PLAY "T255G32F32E32D32C32"
FOR X = 1 TO 225
PSET (X + 50, 155)
NEXT
SLEEP 1
CLS
CIRCLE (150, 100), 50, 4
LINE (175, 63)-(125, 137), 4
PAINT (145, 100), 4, 4
PUT (20, 30), M, XOR
PUT (50, 100), S1, XOR
LOCATE 23
PRINT "     PRESS SPACEBAR TO CONTINUE."
DO WHILE INKEY$ <> " "
PLAY "O2A8G8A2G16F16E16D16C+2D1P2"
A$ = INKEY$
IF A$ = " " THEN GOTO SKIP:
PLAY "O1A8G8A2E4F4C+4D1P8"
LOOP
SKIP:
ERASE SDM, M, S1
DIM MS(5000)
GET (19, 29)-(276, 151), MS
MENUSCREEN:
CLS
PUT (1, 1), MS, PSET
MENU
POSY = 133
PUT (88, POSY), TMANS, PSET
POSITION = 1
DO
TSC$ = INKEY$
TSC$ = UCASE$(TSC$)
TSC = VAL(TSC$)
SELECT CASE TSC
        CASE 8
                IF POSITION > 1 THEN
                        POSITION = POSITION - 1
                        PUT (88, POSY), ETMANS, PSET
                        POSY = POSY - 16
                        PUT (88, POSY), TMANS, PSET
END IF
        CASE 2
                IF POSITION < 3 THEN
                        POSITION = POSITION + 1
                        PUT (88, POSY), ETMANS, PSET
                        POSY = POSY + 16
                        PUT (88, POSY), TMANS, PSET
                END IF
END SELECT
IF TSC$ = "S" THEN
        SELECT CASE POSITION
                CASE 1
                        GOTO GAME
                CASE 2
INSTRUCTIONS
                        GOTO MENUSCREEN
                CASE 3
                        QUIT
        END SELECT
END IF
LOOP
GAME:
CLEAR
  ON ERROR GOTO FIX1
CLS
DD$ = "A"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP
FIX1:
CLEAR
  ON ERROR GOTO FIX2
DD$ = "B"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP
FIX2:
CLEAR
  ON ERROR GOTO BIGOOPS
DD$ = "C"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP
BIGOOPS:
CLS
SCREEN 7
COLOR 4
CENTER 10, "UH, OH!!!"
BEEP
BEEP
BEEP
SLEEP 1
CENTER 12, "YOU DON'T HAVE THE DATA FILES!"
SLEEP 1
CENTER 14, "NAUGHTY, NAUGHTY!"
SLEEP 4
CLS
END
SKP:
CLS
COLOR 4
SOUNDT = 1
CLS
CONTROLS
PRINT : PRINT "WHAT IS YOUR NAME (14 CHARACTERS MAX)?"
INPUTNAME:
LOCATE 18
INPUT NAME$
IF LEN(NAME$) > 14 THEN
        LOCATE 18
        PRINT STRING$(40, " ")
        GOTO INPUTNAME
END IF
NAME$ = UCASE$(NAME$)
IF NAME$ = "STEPHEN" THEN CHEAT = 1
OPEN DD$ + ":MSINFO.DAT" FOR OUTPUT AS #1
        WRITE #1, ML$, MR$, D$, K$, P$, F$, B$, S$, NAME$, CHEAT
CLOSE #1
CLS
CENTER 12, "LOADING ..."
DIM SHARED P(1 TO 1650)
DIM SHARED FO(1 TO 525)
COUNT = 3
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
DEF SEG = VARSEG(P(1))
BLOAD DD$ + ":P.DAT", VARPTR(P(1))
DEF SEG
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
DEF SEG = VARSEG(FO(1))
BLOAD DD$ + ":FO.DAT", VARPTR(FO(1))
DEF SEG
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
OPEN DD$ + ":MSMAP" FOR INPUT AS #1
        INPUT #1, AAA
CLOSE #1
DIM MAP(1 TO AAA)
DEF SEG = VARSEG(MAP(1))
BLOAD DD$ + ":MSMAP.BAS", VARPTR(MAP(1))
DEF SEG
CLS
SCREEN 7, , 1, 0
CLS
CIRCLE (10, 11), 2, 14
LINE (10, 13)-(10, 16), 14
LINE (10, 16)-(8, 20), 14
LINE (10, 16)-(12, 20), 14
LINE (10, 15)-(8, 15), 14
LINE (10, 15)-(12, 15), 14
DIM SHARED MANS(50)
GET (7, 8)-(13, 21), MANS
CLS
CIRCLE (23, 20), 5, 2
LINE (19, 18)-(26, 19), 4, BF
LINE (23, 25)-(26, 35), 2
LINE (26, 35)-(29, 45), 2
LINE (26, 35)-(22, 38), 2
LINE (22, 38)-(20, 45), 2
LINE (26, 29)-(29, 33), 2
LINE (30, 28)-(29, 33), 2
LINE (26, 29)-(13, 25), 2
DIM SHARED SPP(150)
GET (12, 14)-(31, 46), SPP
CLS
DIM SHARED PPE(150)
GET (1, 1)-(20, 34), PPE
CIRCLE (100, 99), 5, 14
LINE (105, 99)-(125, 101), 14
LINE (125, 101)-(140, 99), 14
LINE (125, 101)-(140, 108), 14
LINE (115, 101)-(110, 104), 14
LINE (110, 104)-(117, 106), 14
LINE (115, 100)-(112, 96), 14
LINE (112, 96)-(120, 98), 14
DIM SHARED PPDIE2(150)
GET (94, 93)-(141, 109), PPDIE2
CLS
SCREEN 7, , , 1
FOREST:
OPONENT = 1
CLS
COLOR 2
LOCATE 3, 13
PRINT "THE FOREST"
PUT (15, 50), MAP, PSET
FOR PP = 1 TO 10
DIM COVER(200)
GET (45, 104)-(60, 120), COVER
PUT (45, 104), MANS, OR
FOR PPP = 1 TO 2000
NEXT
PUT (45, 104), COVER, PSET
FOR PPP = 1 TO 2000
NEXT
NEXT
PUT (45, 104), MANS, OR
ROUND = 1
DIM SHARED S(1650)
DEF SEG = VARSEG(S(1))
BLOAD DD$ + ":S.DAT", VARPTR(S(1))
DEF SEG
CLS
FIGHT1:
SCREEN 7, , 1, 0
CLS
COLOR 11
LOCATE 1, 1
PRINT NAME$
LOCATE 2, 1
PRINT "SNAKE"
DIM SHARED NAMEP(125)
GET (0, 0)-(LEN(NAME$) * 10, 6), NAMEP
DIM SHARED NAMEO(500)
GET (0, 8)-(40, 17), NAMEO
COLOR , 0
CLS
FOREST
STATS
PX = 70
OX = 240
PUT (PX, 165), P(1501), PSET
PUT (OX, 165), S(1501), PSET
SCREEN 7, , , 1
SLEEP 2
DO
A$ = INKEY$
SKIPPAUZ:
SELECT CASE A$
        CASE IS = CHR$(27)
                IF CHEAT = 1 THEN GOTO BRIDGE
        CASE IS = S$
                IF SOUNDT = 1 THEN SOUNDT = 0 ELSE SOUNDT = 1
        CASE IS = P$
                CHECKDUCKP = 0
                PUT (PX, 165), P(751), PSET
                IF PX > OX - 25 THEN
                        IF SOUNDT = 1 THEN
                        PLAY "MBO1T255E32D32C32B32A32"
                        END IF
                        PUT (OX, 165), S(1201), PSET
                        LIFEO 5
                        IF OWP = 1 THEN
                                RESETV ENDROUND
                                RESETV ROUND
                                RESETV WINS
                                RESETV WINP
                                RESETV OWP
                                GOTO BRIDGE
                        END IF
                        IF ENDROUND = 1 THEN
                                ENDROUND = 0
                                GOTO FIGHT1
                        END IF
                        FOR PAUSE = 1 TO 1000
                        NEXT
                        PUT (OX, 165), S(1501), PSET
                        PUT (PX, 165), PPE, PSET
                        PUT (PX, 165), P(1351), PSET
                END IF
        CASE IS = ML$
                CHECKDUCKP = 0
                MCHECK = PX
                PUT (PX, 165), PPE, PSET
                IF CHECK = 0 THEN
                        PX = PX - 5
                        IF PX < 1 THEN PX = 1
                        IF PX < 40 THEN PX = 40
                        PUT (PX, 165), P(1201), PSET
                        CHECK = 1
                        GOTO SKIP1
                END IF
                IF CHECK = 1 THEN
                        PX = PX - 5
                        IF PX < 1 THEN PX = 1
                        IF PX < 40 THEN PX = 40
                        PUT (PX, 165), P(1351), PSET
                        CHECK = 0
                END IF
SKIP1:
        CASE IS = MR$
                CHECKDUCKP = 0
                MCHECK = PX
                PUT (PX, 165), PPE, PSET
                IF CHECK = 0 THEN
                        PX = PX + 5
                        IF PX > OX - 20 THEN PX = OX - 20
                        IF PX > 250 THEN PX = 250
                        PUT (PX, 165), P(1201), PSET
                        CHECK = 1
                        GOTO SKIP2
                END IF
                IF CHECK = 1 THEN
                        PX = PX + 5
                        IF PX > OX - 20 THEN PX = OX - 20
                        IF PX > 250 THEN PX = 250
                        PUT (PX, 165), P(1351), PSET
                        CHECK = 0
                END IF
SKIP2:
        CASE IS = D$
                GOSUB CHANCE
                GOTO SKIP2
CHANCE:
                CHECKDUCKP = 1
                PUT (PX, 165), PPE, PSET
                PUT (PX, 177), P(1051), PSET
RETURN
        CASE IS = F$
                IF FCHECKP < 3 THEN
                        IF OX - PX > 100 THEN GOSUB CHANCEO
                        CHECKDUCKP = 0
                        FCHECKP = FCHECKP + 1
                        PUT (PX, 165), PPE, PSET
                        PUT (PX, 165), P(901), PSET
                        FOR A = 1 TO 285 - PX
                        PUT (PX + 15 + A, 165), FO(326), PSET
                        IF PX + 15 + A > OX - 20 AND CHECKDUCKO = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                F = 1
                                LIFEO 20
                                F = 0
                                IF OWP = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWP
                                        GOTO BRIDGE
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO FIGHT1
                                END IF
                                PUT (PX + 15 + A, 165), PPE, PSET
                                PUT (OX + 10, 165), PPE, PSET
                                PUT (OX, 165), S(1201), PSET
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                GOTO SKIP3
                        END IF
                        NEXT
SKIP3:
                        PUT (PX + 12 + A, 165), PPE, PSET
                        IF PX + 15 + A > OX - 20 AND CHECKDUCKO = 0 THEN
                        PUT (OX, 165), S(1501), PSET
                        END IF
                END IF
                CASE IS = K$
                        PUT (PX, 165), PPE, PSET
                        IF PX >= OX - 25 AND CHECKDUCKO = 0 THEN
                                PUT (OX, 165), PPE, PSET
                        END IF
                        PUT (PX, 173), P(601), OR
                        IF PX >= OX - 25 AND CHECKDUCKO = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                K = 1
                                LIFEO 10
                                K = 0
                                IF OWP = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWP
                                        GOTO BRIDGE
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO FIGHT1
                                END IF
                                PUT (OX, 173), S(1051), OR
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                PUT (OX, 165), PPE, PSET
                                PUT (PX, 165), PPE, PSET
                                PUT (OX + 5, 165), PPE, PSET
                                PUT (PX, 165), P(1351), PSET
                        END IF
                        IF PX < OX - 25 THEN
                                FOR PAUSE = 1 TO 700
                                NEXT
                        END IF
                        PUT (PX, 165), PPE, PSET
                        PUT (PX + 15, 165), PPE, PSET
                        PUT (PX, 165), P(1351), PSET
                        IF PX >= OX - 25 AND CHCECKDUCKO = 0 THEN
                                PUT (OX, 165), S(1501), PSET
                        ELSE
                                PUT (OX, 165), S(1351), PSET
                        END IF
        END SELECT
RANDOMIZE TIMER
SNM = INT((RND * 99) + 1)
SELECT CASE SNM
        CASE IS < 35
                        CHECKDUCKO = 0
                        PUT (OX, 165), PPE, PSET
                        IF CHECKS = 0 THEN
                        OX = OX - 5
                        IF OX < PX + 20 THEN OX = PX + 20
                        IF OX < 60 THEN OX = 60
                        PUT (OX, 165), S(601), PSET
                        CHECKS = 1
                        GOTO SKIPS1
                        END IF
                        IF CHECKS = 1 THEN
                        OX = OX - 5
                        IF OX < PX + 20 THEN OX = PX + 20
                        IF OX < 60 THEN OX = 60
                        PUT (OX, 165), S(1351), PSET
                        CHECKS = 0
                        END IF
SKIPS1:
        CASE 36 TO 50
                CHECKDUCKO = 0
                PUT (OX, 165), PPE, PSET
                IF CHECKS = 0 THEN
                        OX = OX + 5
                        IF OX > 270 THEN OX = 270
                        PUT (OX, 165), S(601), PSET
                        CHECKS = 1
                        GOTO SKIPS2
                END IF
                IF CHECKS = 1 THEN
                        OX = OX + 5
                        IF OX > 270 THEN OX = 270
                        PUT (OX, 165), S(1351), PSET
                CHECKS = 0
                END IF
SKIPS2:
        CASE 51 TO 65
                CHECKDUCKO = 0
                IF OX < PX + 25 THEN
                        PUT (OX, 165), PPE, PSET
                        PUT (OX, 165), SPP, PSET
                        IF OX < PX + 25 AND CHECKDUCKP = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                PUT (PX, 165), P(451), PSET
                                LIFEP 5
                                IF OWO = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWO
                                        GOSUB CONTINUE
                                        GOTO FOREST
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO FIGHT1
                                END IF
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                PUT (PX, 165), P(1501), PSET
                                PUT (OX, 165), PPE, PSET
                                PUT (OX, 165), S(1351), PSET
                        END IF
                END IF
        CASE 66 TO 90
                        CHECKDUCKO = 0
                        IF OX <= PX + 25 THEN
                                PUT (OX, 165), PPE, PSET
                                IF OX <= PX + 25 THEN
                                        PUT (PX, 165), PPE, PSET
                                END IF
                                PUT (OX, 173), S(151), OR
                                IF OX <= PX + 25 THEN
                                        CHECKDUCKP = 0
                                        IF SOUNDT = 1 THEN
                                        PLAY "MBO1T255E32D32C32B32A32"
                                        END IF
                                        K = 1
                                        LIFEP 10
                                        K = 0
                                        IF OWO = 1 THEN
                                                RESETV ENDROUND
                                                RESETV ROUND
                                                RESETV WINS
                                                RESETV WINP
                                                RESETV OWO
                                                GOSUB CONTINUE
                                                GOTO FOREST
                                        END IF
                                        IF ENDROUND = 1 THEN
                                                ENDROUND = 0
                                                GOTO FIGHT1
                                        END IF
                                        PUT (PX, 173), P(301), OR
                                        FOR PAUSE = 1 TO 1000
                                        NEXT
                                        PUT (PX, 165), PPE, PSET
                                        PUT (PX + 10, 165), PPE, PSET
                                        PUT (OX, 165), PPE, PSET
                                        PUT (PX - 5, 165), PPE, PSET
                                        PUT (OX, 165), S(1351), PSET
                                END IF
                                IF OX > PX + 25 THEN
                                        FOR PAUSE = 1 TO 700
                                        NEXT
                                END IF
                                PUT (OX, 165), PPE, PSET
                                PUT (OX + 15, 165), PPE, PSET
                                PUT (OX, 165), S(1351), PSET
                                IF OX <= PX + 25 THEN
                                        PUT (PX, 165), P(1501), PSET
                                ELSE
                                        PUT (PX, 165), PPE, PSET
                                        PUT (PX, 165), P(1351), PSET
                                END IF
                        END IF
        CASE 91 TO 95
                GOSUB CHANCEO
                GOTO SKIPS2
CHANCEO:
                CHECKDUCKO = 1
                PUT (OX, 165), PPE, PSET
                PUT (OX, 177), S(451), PSET
RETURN
        CASE IS > 95
                IF FCHECKO < 3 THEN
                        FCHECKO = FCHECKO + 1
                        CHECKDUCKO = 0
                        PUT (OX, 165), PPE, PSET
                        PUT (OX, 165), S(301), PSET
                        FOR A = 1 TO OX - 18
                        A$ = INKEY$
                        IF A$ = D$ THEN GOSUB CHANCE
                        PUT (OX - 17 - A, 165), FO(426), PSET
                        IF OX - 17 - A < PX + 20 AND CHECKDUCKP = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                F = 1
                                LIFEP 20
                                F = 0
                                IF OWO = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWO
                                        GOSUB CONTINUE
                                        GOTO FOREST
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO FIGHT1
                                END IF
                                PUT (OX - 17 - A, 165), PPE, PSET
                                PUT (PX, 165), PPE, PSET
                                PUT (PX, 165), P(451), PSET
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                GOTO SKIPS3
                        END IF
                        NEXT
SKIPS3:
                        PUT (OX - 17 - A, 165), PPE, PSET
                        IF CHECKDUCKP = 0 THEN
                        PUT (PX, 165), P(1501), PSET
                        END IF
                END IF
END SELECT
FOR PAUZ = 1 TO 500
A$ = INKEY$
IF A$ <> "" THEN
        GOTO SKIPPAUZ
END IF
NEXT
LOOP
BRIDGE:
CLEAR
  ON ERROR GOTO FIX1B
CLS
DD$ = "A"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP2
FIX1B:
CLEAR
  ON ERROR GOTO FIX2B
DD$ = "B"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP2
FIX2B:
CLEAR
  ON ERROR GOTO BIGOOPS2
DD$ = "C"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP2
BIGOOPS2:
CLS
SCREEN 7
COLOR 4
CENTER 10, "UH, OH!!!"
BEEP
BEEP
BEEP
SLEEP 1
CENTER 12, "YOU DON'T HAVE THE DATA FILES!"
SLEEP 1
CENTER 14, "NAUGHTY, NAUGHTY!"
SLEEP 4
CLS
END
SKP2:
OPEN DD$ + ":MSINFO.DAT" FOR INPUT AS #1
        INPUT #1, ML$, MR$, D$, K$, P$, F$, B$, S$, NAME$, CHEAT
        CLOSE #1
OPONENT = 2
CLS
COLOR 4
COUNT = 3
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
DEF SEG = VARSEG(P(1))
BLOAD DD$ + ":P.DAT", VARPTR(P(1))
DEF SEG
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
DEF SEG = VARSEG(FO(1))
BLOAD DD$ + ":FO.DAT", VARPTR(FO(1))
DEF SEG
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
OPEN DD$ + ":MSMAP" FOR INPUT AS #1
        INPUT #1, AAA
CLOSE #1
DIM MAP(1 TO AAA)
DEF SEG = VARSEG(MAP(1))
BLOAD DD$ + ":MSMAP.BAS", VARPTR(MAP(1))
DEF SEG
ROUND = 1
CLS
SCREEN 7, , 1, 0
CIRCLE (10, 11), 2, 14
LINE (10, 13)-(10, 16), 14
LINE (10, 16)-(8, 20), 14
LINE (10, 16)-(12, 20), 14
LINE (10, 15)-(8, 15), 14
LINE (10, 15)-(12, 15), 14
GET (7, 8)-(13, 21), MANS
CLS
SCREEN 7, , , 1
COLOR 6
LOCATE 3, 13
PRINT "THE BRIDGE"
PUT (15, 50), MAP, PSET
FOR PP = 1 TO 10
GET (125, 104)-(140, 120), COVER
PUT (125, 104), MANS, OR
FOR PPP = 1 TO 2000
NEXT
PUT (125, 104), COVER, PSET
FOR PPP = 1 TO 2000
NEXT
NEXT
PUT (125, 104), MANS, OR
DIM SHARED B(1650)
DEF SEG = VARSEG(B(1))
BLOAD DD$ + ":B.DAT", VARPTR(B(1))
DEF SEG
BFIGHT1:
SCREEN 7, , 1, 0
CLS
GET (1, 1)-(20, 34), PPE
CIRCLE (100, 99), 5, 14
LINE (105, 99)-(125, 101), 14
LINE (125, 101)-(140, 99), 14
LINE (125, 101)-(140, 108), 14
LINE (115, 101)-(110, 104), 14
LINE (110, 104)-(117, 106), 14
LINE (115, 100)-(112, 96), 14
LINE (112, 96)-(120, 98), 14
GET (94, 93)-(141, 109), PPDIE2
CLS
COLOR 11
LOCATE 1, 1
PRINT NAME$
GET (0, 0)-(LEN(NAME$) * 10, 6), NAMEP
LOCATE 2, 1
PRINT "BUZZ"
GET (0, 8)-(40, 17), NAMEO
COLOR , 0
BRIDGE
STATS
PX = 70
OX = 240
PUT (PX, 116), P(1501), PSET
PUT (OX, 115), B(1501), PSET
SCREEN 7, , , 1
SLEEP 2
PUT (PX, 116), P(1351), PSET
PUT (OX, 115), B(1351), PSET
DO
A$ = INKEY$
BSKIPPAUZ:
SELECT CASE A$
        CASE IS = CHR$(244)
                IF WINP = 1 AND LOO > 100 THEN
                        IF PX > OX - 25 THEN
                        OPEN DD$ + ":YMANF" FOR INPUT AS #1
                                INPUT #1, AAA, LIMITX, LIMITY
                        CLOSE #1
                        DIM SHARED PMAN(1 TO AAA)
                        DEF SEG = VARSEG(PMAN(1))
                        BLOAD DD$ + ":YMANF.SKP", VARPTR(PMAN(1))
                        DEF SEG
                        OPEN DD$ + ":BMANF" FOR INPUT AS #1
                                INPUT #1, AAA, LIMITX, LIMITY
                        CLOSE #1
                        DIM SHARED BMAN(1 TO AAA)
                        DEF SEG = VARSEG(BMAN(1))
                        BLOAD DD$ + ":BMANF.SKP", VARPTR(BMAN(1))
                        DEF SEG
                        OPEN DD$ + ":BMANF2" FOR INPUT AS #1
                                INPUT #1, AAA, LIMITX, LIMITY
                        CLOSE #1
                        DIM SHARED BMAN2(1 TO AAA)
                        DEF SEG = VARSEG(BMAN2(1))
                        BLOAD DD$ + ":BMANF2.SKP", VARPTR(BMAN2(1))
                        DEF SEG
                        OPEN DD$ + ":BMAND" FOR INPUT AS #1
                                INPUT #1, AAA, LIMITX, LIMITY
                        CLOSE #1
                        DIM SHARED BMAND(1 TO AAA)
                        DEF SEG = VARSEG(BMAND(1))
                        BLOAD DD$ + ":BMAND.SKP", VARPTR(BMAND(1))
                        DEF SEG
                        OPEN DD$ + ":CLOUD" FOR INPUT AS #1
                                INPUT #1, AAA, LIMITX, LIMITY
                        CLOSE #1
                        DIM SHARED CLOUD(1 TO AAA)
                        DEF SEG = VARSEG(CLOUD(1))
                        BLOAD DD$ + ":CLOUD.SKP", VARPTR(CLOUD(1))
                        DEF SEG
                        CLS
                        BRIGFATALPUNCH
                        LOO = 0
                        LOP = 0
                        RESETV ENDROUND
                        RESETV ROUND
                        RESETV WINS
                        RESETV WINP
                        RESETV OWP
                        GOTO DUNGEON
                        END IF
                END IF
        CASE IS = CHR$(27)
                IF CHEAT = 1 THEN GOTO DUNGEON
        CASE IS = S$
                IF SOUNDT = 1 THEN SOUNDT = 0 ELSE SOUNDT = 1
        CASE IS = P$
                CHECKDUCKP = 0
                PUT (PX, 116), P(751), PSET
                IF PX > OX - 25 THEN
                        IF SOUNDT = 1 THEN
                        PLAY "MBO1T255E32D32C32B32A32"
                        END IF
                        PUT (OX, 115), B(1201), PSET
                        LIFEO 3
                        IF OWP = 1 THEN
                                RESETV ENDROUND
                                RESETV ROUND
                                RESETV WINS
                                RESETV WINP
                                RESETV OWP
                                GOTO DUNGEON
                        END IF
                        IF ENDROUND = 1 THEN
                                ENDROUND = 0
                                GOTO BFIGHT1
                        END IF
                        FOR PAUSE = 1 TO 1000
                        NEXT
                        PUT (OX, 115), PPE, PSET
                        PUT (OX, 115), B(1501), PSET
                        PUT (PX, 116), PPE, PSET
                        PUT (PX, 116), P(1351), PSET
                END IF
        CASE IS = ML$
                CHECKDUCKP = 0
                MCHECK = PX
                PUT (PX, 116), PPE, PSET
                IF CHECK = 0 THEN
                        PX = PX - 5
                        IF PX < 1 THEN PX = 1
                        IF PX < 40 THEN PX = 40
                        PUT (PX, 116), P(1201), PSET
                        CHECK = 1
                        GOTO BSKIP1
                END IF
                IF CHECK = 1 THEN
                        PX = PX - 5
                        IF PX < 1 THEN PX = 1
                        IF PX < 40 THEN PX = 40
                        PUT (PX, 116), P(1351), PSET
                        CHECK = 0
                END IF
BSKIP1:
        CASE IS = MR$
                CHECKDUCKP = 0
                MCHECK = PX
                PUT (PX, 116), PPE, PSET
                IF CHECK = 0 THEN
                        PX = PX + 5
                        IF PX > OX - 20 THEN PX = OX - 20
                        IF PX > 250 THEN PX = 250
                        PUT (PX, 116), P(1201), PSET
                        CHECK = 1
                        GOTO BSKIP2
                END IF
                IF CHECK = 1 THEN
                        PX = PX + 5
                        IF PX > OX - 20 THEN PX = OX - 20
                        IF PX > 250 THEN PX = 250
                        PUT (PX, 116), P(1351), PSET
                        CHECK = 0
                END IF
BSKIP2:
        CASE IS = D$
                GOSUB BCHANCE
                GOTO BSKIP2
BCHANCE:
                CHECKDUCKP = 1
                PUT (PX, 116), PPE, PSET
                PUT (PX, 129), P(1051), PSET
RETURN
        CASE IS = F$
                IF FCHECKP < 3 THEN
                        IF OX - PX > 100 THEN GOSUB BCHANCEO
                        CHECKDUCKP = 0
                        FCHECKP = FCHECKP + 1
                        PUT (PX, 116), PPE, PSET
                        PUT (PX, 116), P(901), PSET
                        FOR A = 1 TO 285 - PX
                        PUT (PX + 15 + A, 116), FO(326), PSET
                        IF PX + 15 + A > OX - 20 AND CHECKDUCKO = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                F = 1
                                LIFEO 10
                                F = 0
                                IF OWP = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWP
                                        GOTO DUNGEON
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO BFIGHT1
                                END IF
                                PUT (PX + 15 + A, 116), PPE, PSET
                                PUT (OX + 10, 115), PPE, PSET
                                PUT (OX, 115), B(1201), PSET
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                GOTO BSKIP3
                        END IF
                        NEXT
BSKIP3:
                        PUT (PX + 12 + A, 116), PPE, PSET
                        IF PX + 15 + A > OX - 20 AND CHECKDUCKO = 0 THEN
                        PUT (OX, 115), PPE, PSET
                        PUT (OX, 115), B(1501), PSET
                        END IF
                END IF
                CASE IS = K$
                        PUT (PX, 116), PPE, PSET
                        IF PX >= OX - 25 AND CHECKDUCKO = 0 THEN
                                PUT (OX, 115), PPE, PSET
                        END IF
                        PUT (PX, 124), P(601), OR
                        IF PX >= OX - 25 AND CHECKDUCKO = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                K = 1
                                LIFEO 5
                                K = 0
                                IF OWP = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWP
                                        GOTO DUNGEON
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO BFIGHT1
                                END IF
                                PUT (OX, 122), B(1051), OR
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                PUT (OX, 115), PPE, PSET
                                PUT (PX, 116), PPE, PSET
                                PUT (OX + 8, 115), PPE, PSET
                                PUT (PX, 116), P(1351), PSET
                        END IF
                        IF PX < OX - 25 THEN
                                FOR PAUSE = 1 TO 700
NEXT
                        END IF
                        PUT (PX, 116), PPE, PSET
                        PUT (PX + 15, 116), PPE, PSET
                        PUT (PX, 116), P(1351), PSET
                        IF PX >= OX - 25 AND CHCECKDUCKO = 0 THEN
                                PUT (OX, 115), B(1501), PSET
                        ELSE
                                PUT (OX, 115), B(1351), PSET
                        END IF
        END SELECT
RANDOMIZE TIMER
SNM = INT((RND * 99) + 1)
SELECT CASE SNM
        CASE IS < 35
                        CHECKDUCKO = 0
                        PUT (OX, 115), PPE, PSET
                        IF CHECKS = 0 THEN
                                OX = OX - 5
                                IF OX < PX + 20 THEN OX = PX + 20
                                IF OX < 60 THEN OX = 60
                                PUT (OX, 115), B(601), PSET
                                CHECKS = 1
                                GOTO BSKIPS1
                        END IF
                                IF CHECKS = 1 THEN
                                        OX = OX - 5
                                        IF OX < PX + 20 THEN OX = PX + 20
                                        IF OX < 60 THEN OX = 60
                                        PUT (OX, 115), B(1351), PSET
                                        CHECKS = 0
                                END IF
BSKIPS1:
        CASE 36 TO 50
                CHECKDUCKO = 0
                PUT (OX, 115), PPE, PSET
                IF CHECKS = 0 THEN
                        OX = OX + 5
                        IF OX > 270 THEN OX = 270
                        PUT (OX, 115), B(601), PSET
                        CHECKS = 1
                        GOTO BSKIPS2
                END IF
                IF CHECKS = 1 THEN
                        OX = OX + 5
                        IF OX > 270 THEN OX = 270
                        PUT (OX, 115), B(1351), PSET
                CHECKS = 0
                END IF
BSKIPS2:
        CASE 51 TO 65
                CHECKDUCKO = 0
                IF OX < PX + 25 THEN
                        PUT (OX, 115), PPE, PSET
                        PUT (OX, 115), B(1), PSET
                        IF OX < PX + 25 AND CHECKDUCKP = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                PUT (PX, 116), P(451), PSET
                                LIFEP 5
                                IF OWO = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWO
                                        GOSUB CONTINUE
                                        GOTO BRIDGE
                                END IF
                              
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO BFIGHT1
                                END IF
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                PUT (PX, 116), P(1501), PSET
                                PUT (OX, 115), PPE, PSET
                                PUT (OX, 115), B(1351), PSET
                        END IF
                END IF
        CASE 66 TO 90
                        CHECKDUCKO = 0
                        IF OX <= PX + 25 THEN
                                PUT (OX, 115), PPE, PSET
                                IF OX <= PX + 25 THEN
                                        PUT (PX, 116), PPE, PSET
                                END IF
                                PUT (OX, 122), B(151), OR
                                IF OX <= PX + 25 THEN
                                        CHECKDUCKP = 0
                                        IF SOUNDT = 1 THEN
                                        PLAY "MBO1T255E32D32C32B32A32"
                                        END IF
                                        K = 1
                                        LIFEP 10
                                        K = 0
                                        IF OWO = 1 THEN
                                                RESETV ENDROUND
                                                RESETV ROUND
                                                RESETV WINS
                                                RESETV WINP
                                                RESETV OWO
                                                GOSUB CONTINUE
                                                GOTO BRIDGE
                                        END IF
                                        IF ENDROUND = 1 THEN
                                                ENDROUND = 0
                                                GOTO BFIGHT1
                                        END IF
                                        PUT (PX, 123), P(301), OR
                                        FOR PAUSE = 1 TO 1000
                                        NEXT
                                        PUT (PX, 116), PPE, PSET
                                        PUT (PX + 10, 116), PPE, PSET
                                        PUT (OX, 115), PPE, PSET
                                        PUT (PX - 5, 116), PPE, PSET
                                        PUT (OX, 115), B(1351), PSET
                                END IF
                                IF OX > PX + 25 THEN
                                        FOR PAUSE = 1 TO 700
                                        NEXT
                                END IF
                                PUT (OX, 115), PPE, PSET
                                PUT (OX + 17, 115), PPE, PSET
                                PUT (OX, 115), B(1351), PSET
                                IF OX <= PX + 25 THEN
                                        PUT (PX, 116), P(1501), PSET
                                ELSE
                                        PUT (PX, 116), PPE, PSET
                                        PUT (PX, 116), P(1351), PSET
                                END IF
                        END IF
        CASE 91 TO 95
                GOSUB BCHANCEO
                GOTO BSKIPS2
BCHANCEO:
                CHECKDUCKO = 1
                PUT (OX, 115), PPE, PSET
                PUT (OX, 127), B(451), PSET
RETURN
        CASE IS > 95
                IF FCHECKO < 3 THEN
                        FCHECKO = FCHECKO + 1
                        CHECKDUCKO = 0
                        PUT (OX, 115), PPE, PSET
                        PUT (OX, 115), B(301), PSET
                        FOR A = 1 TO OX - 18
                        A$ = INKEY$
                        IF A$ = D$ THEN GOSUB BCHANCE
                        PUT (OX - 17 - A, 115), FO(51), PSET
                        IF OX - 17 - A < PX + 20 AND CHECKDUCKP = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                F = 1
                                LIFEP 20
                                F = 0
                                IF OWO = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWO
                                        GOSUB CONTINUE
                                        GOTO BRIDGE
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO BFIGHT1
                                END IF
                                PUT (OX - 17 - A, 115), PPE, PSET
                                PUT (PX, 116), PPE, PSET
                                PUT (PX, 116), P(451), PSET
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                GOTO BSKIPS3
                        END IF
                        NEXT
BSKIPS3:
                        PUT (OX - 17 - A, 115), PPE, PSET
                        IF CHECKDUCKP = 0 THEN
                        PUT (PX, 116), P(1501), PSET
                        END IF
                END IF
END SELECT
FOR PAUZ = 1 TO 500
A$ = INKEY$
IF A$ <> "" THEN
        GOTO BSKIPPAUZ
END IF
NEXT
LOOP
DUNGEON:
CLEAR
  ON ERROR GOTO FIX1C
CLS
DD$ = "A"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP3
FIX1C:
CLEAR
  ON ERROR GOTO FIX2C
DD$ = "B"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP3
FIX2C:
CLEAR
  ON ERROR GOTO BIGOOPS3
DD$ = "C"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP3
BIGOOPS3:
CLS
SCREEN 7
COLOR 4
CENTER 10, "UH, OH!!!"
BEEP
BEEP
BEEP
SLEEP 1
CENTER 12, "YOU DON'T HAVE THE DATA FILES!"
SLEEP 1
CENTER 14, "NAUGHTY, NAUGHTY!"
SLEEP 4
CLS
END
SKP3:
OPEN DD$ + ":MSINFO.DAT" FOR INPUT AS #1
        INPUT #1, ML$, MR$, D$, K$, P$, F$, B$, S$, NAME$, CHEAT
CLOSE #1
OPONENT = 3
CLS
COLOR 4
COUNT = 3
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
DEF SEG = VARSEG(P(1))
BLOAD DD$ + ":P.DAT", VARPTR(P(1))
DEF SEG
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
DEF SEG = VARSEG(FO(1))
BLOAD DD$ + ":FO.DAT", VARPTR(FO(1))
DEF SEG
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
OPEN DD$ + ":MSMAP" FOR INPUT AS #1
        INPUT #1, AAA
CLOSE #1
DIM MAP(1 TO AAA)
DEF SEG = VARSEG(MAP(1))
BLOAD DD$ + ":MSMAP.BAS", VARPTR(MAP(1))
DEF SEG
SCREEN 7, , 1, 0
CLS
CIRCLE (10, 11), 2, 14
LINE (10, 13)-(10, 16), 14
LINE (10, 16)-(8, 20), 14
LINE (10, 16)-(12, 20), 14
LINE (10, 15)-(8, 15), 14
LINE (10, 15)-(12, 15), 14
GET (7, 8)-(13, 21), MANS
CLS
SCREEN 7, , , 1
ROUND = 1
COLOR 7
CENTER 1, "THE DUNGEON "
PUT (15, 50), MAP, PSET
FOR PP = 1 TO 10
GET (230, 111)-(245, 127), COVER
PUT (230, 111), MANS, OR
FOR PPP = 1 TO 2000
NEXT
PUT (230, 111), COVER, PSET
FOR PPP = 1 TO 2000
NEXT
NEXT
PUT (230, 111), MANS, OR
DIM SHARED J(1650)
DEF SEG = VARSEG(J(1))
BLOAD DD$ + ":J.DAT", VARPTR(J(1))
DEF SEG
JFIGHT1:
SCREEN 7, , 1, 0
CLS
GET (1, 1)-(20, 34), PPE
CIRCLE (100, 99), 5, 14
LINE (105, 99)-(125, 101), 14
LINE (125, 101)-(140, 99), 14
LINE (125, 101)-(140, 108), 14
LINE (115, 101)-(110, 104), 14
LINE (110, 104)-(117, 106), 14
LINE (115, 100)-(112, 96), 14
LINE (112, 96)-(120, 98), 14
GET (94, 93)-(141, 109), PPDIE2
CLS
COLOR 11
LOCATE 1, 1
PRINT NAME$
LOCATE 2, 1
PRINT "JAG"
GET (0, 0)-(LEN(NAME$) * 10, 6), NAMEP
GET (0, 8)-(40, 17), NAMEO
COLOR , 0
DUNGEON
STATS
PX = 70
OX = 240
PUT (PX, 167), P(1501), PSET
PUT (OX, 165), J(1501), PSET
SCREEN 7, , , 1
SLEEP 2
PUT (PX, 167), P(1351), PSET
PUT (OX, 165), J(1351), PSET
DO
A$ = INKEY$
JSKIPPAUZ:
SELECT CASE A$
        CASE IS = CHR$(27)
                IF CHEAT = 1 THEN GOTO THRONEROOM
        CASE IS = S$
                IF SOUNDT = 1 THEN SOUNDT = 0 ELSE SOUNDT = 1
        CASE IS = P$
                CHECKDUCKP = 0
                PUT (PX, 167), P(751), PSET
                IF PX > OX - 25 THEN
                        IF SOUNDT = 1 THEN
                        PLAY "MBO1T255E32D32C32B32A32"
                        END IF
                        PUT (OX, 165), J(1201), PSET
                        LIFEO 1
                        IF OWP = 1 THEN
                                RESETV ENDROUND
                                RESETV ROUND
                                RESETV WINS
                                RESETV WINP
                                RESETV OWP
                                GOTO THRONEROOM
                        END IF
                        IF ENDROUND = 1 THEN
                                ENDROUND = 0
                                GOTO JFIGHT1
                        END IF
                        FOR PAUSE = 1 TO 1000
                        NEXT
                        PUT (OX, 165), J(1501), PSET
                        PUT (PX, 165), PPE, PSET
                        PUT (PX, 167), P(1351), PSET
                END IF
        CASE IS = ML$
                CHECKDUCKP = 0
                MCHECK = PX
                PUT (PX, 165), PPE, PSET
                IF CHECK = 0 THEN
                        PX = PX - 5
                        IF PX < 1 THEN PX = 1
                        IF PX < 40 THEN PX = 40
                        PUT (PX, 167), P(1201), PSET
                        CHECK = 1
                        GOTO JSKIP1
                END IF
                IF CHECK = 1 THEN
                        PX = PX - 5
                        IF PX < 1 THEN PX = 1
                        IF PX < 40 THEN PX = 40
                        PUT (PX, 167), P(1351), PSET
                        CHECK = 0
                END IF
JSKIP1:
        CASE IS = MR$
                CHECKDUCKP = 0
                MCHECK = PX
                PUT (PX, 165), PPE, PSET
                IF CHECK = 0 THEN
                        PX = PX + 5
                        IF PX > OX - 20 THEN PX = OX - 20
                        IF PX > 250 THEN PX = 250
                        PUT (PX, 167), P(1201), PSET
                        CHECK = 1
                        GOTO JSKIP2
                END IF
                IF CHECK = 1 THEN
                        PX = PX + 5
                        IF PX > OX - 20 THEN PX = OX - 20
                        IF PX > 250 THEN PX = 250
                        PUT (PX, 167), P(1351), PSET
                        CHECK = 0
                END IF
JSKIP2:
        CASE IS = D$
                GOSUB JCHANCE
                GOTO JSKIP2
JCHANCE:
                CHECKDUCKP = 1
                PUT (PX, 165), PPE, PSET
                PUT (PX, 179), P(1051), PSET
RETURN
        CASE IS = F$
                IF FCHECKP < 3 THEN
                        IF OX - PX > 100 THEN GOSUB JCHANCEO
                        CHECKDUCKP = 0
                        FCHECKP = FCHECKP + 1
                        PUT (PX, 165), PPE, PSET
                        PUT (PX, 167), P(901), PSET
                        FOR A = 1 TO 285 - PX
                        PUT (PX + 15 + A, 167), FO(326), PSET
                        IF PX + 15 + A > OX - 20 AND CHECKDUCKO = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                F = 1
                                LIFEO 5
                                F = 0
                                IF OWP = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWP
                                        GOTO THRONEROOM
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO JFIGHT1
                                END IF
                                PUT (PX + 15 + A, 165), PPE, PSET
                                PUT (OX + 10, 165), PPE, PSET
                                PUT (OX, 165), J(1201), PSET
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                GOTO JSKIP3
                        END IF
                        NEXT
JSKIP3:
                        PUT (PX + 12 + A, 165), PPE, PSET
                        IF PX + 15 + A > OX - 20 AND CHECKDUCKO = 0 THEN
                        PUT (OX, 165), J(1501), PSET
                        END IF
                END IF
                CASE IS = K$
                        PUT (PX, 165), PPE, PSET
                        IF PX >= OX - 25 AND CHECKDUCKO = 0 THEN
                                PUT (OX, 165), PPE, PSET
                        END IF
                        PUT (PX, 174), P(601), OR
                        IF PX >= OX - 25 AND CHECKDUCKO = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                K = 1
                                LIFEO 3
                                K = 0
                                IF OWP = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWP
                                        GOTO THRONEROOM
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO JFIGHT1
                                END IF
                                PUT (OX, 172), J(1051), OR
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                PUT (OX, 165), PPE, PSET
                                PUT (PX, 165), PPE, PSET
                                PUT (OX + 15, 165), PPE, PSET
                                PUT (PX, 167), P(1351), PSET
                        END IF
                        IF PX < OX - 25 THEN
                                FOR PAUSE = 1 TO 700
                                NEXT
                        END IF
                        PUT (PX, 165), PPE, PSET
                        PUT (PX + 15, 165), PPE, PSET
                        PUT (PX, 167), P(1351), PSET
                        IF PX >= OX - 25 AND CHCECKDUCKO = 0 THEN
                                PUT (OX, 165), J(1501), PSET
                        ELSE
                                PUT (OX, 165), J(1351), PSET
                        END IF
        END SELECT
RANDOMIZE TIMER
SNM = INT((RND * 99) + 1)
SELECT CASE SNM
        CASE IS < 35
                        CHECKDUCKO = 0
                        PUT (OX + 10, 165), PPE, PSET
                        PUT (OX, 165), PPE, PSET
                        IF CHECKS = 0 THEN
                        OX = OX - 5
                        IF OX < PX + 20 THEN OX = PX + 20
                        IF OX < 60 THEN OX = 60
                        PUT (OX, 165), J(601), PSET
                        CHECKS = 1
                        GOTO JSKIPS1
                        END IF
                        IF CHECKS = 1 THEN
                        OX = OX - 5
                        IF OX < PX + 20 THEN OX = PX + 20
                        IF OX < 60 THEN OX = 60
                        PUT (OX, 165), J(1351), PSET
                        CHECKS = 0
                        END IF
JSKIPS1:
        CASE 36 TO 50
                CHECKDUCKO = 0
                PUT (OX + 10, 165), PPE, PSET
                PUT (OX, 165), PPE, PSET
                IF CHECKS = 0 THEN
                        OX = OX + 5
                        IF OX > 270 THEN OX = 270
                        PUT (OX, 165), J(601), PSET
                        CHECKS = 1
                        GOTO JSKIPS2
                END IF
                IF CHECKS = 1 THEN
                        OX = OX + 5
                        IF OX > 270 THEN OX = 270
                        PUT (OX, 165), J(1351), PSET
                CHECKS = 0
                END IF
JSKIPS2:
        CASE 51 TO 65
                CHECKDUCKO = 0
                IF OX < PX + 25 THEN
                        PUT (OX + 10, 165), PPE, PSET
                        PUT (OX, 165), PPE, PSET
                        PUT (OX, 165), J(1), PSET
                        IF OX < PX + 25 AND CHECKDUCKP = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                PUT (PX, 167), P(451), PSET
                                LIFEP 5
                                IF OWO = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWO
                                        GOSUB CONTINUE
                                        GOTO DUNGEON
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO JFIGHT1
                                END IF
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                PUT (PX, 165), PPE, PSET
                                PUT (PX, 167), P(1501), PSET
                                PUT (OX, 165), PPE, PSET
                                PUT (OX, 165), J(1351), PSET
                        END IF
                END IF
        CASE 66 TO 90
                        CHECKDUCKO = 0
                        IF OX <= PX + 25 THEN
                                PUT (OX + 10, 165), PPE, PSET
                                PUT (OX, 165), PPE, PSET
                                PUT (PX, 165), PPE, PSET
                                PUT (OX, 172), J(151), OR
                                CHECKDUCKP = 0
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                K = 1
                                LIFEP 10
                                K = 0
                                IF OWO = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWO
                                        GOSUB CONTINUE
                                        GOTO DUNGEON
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO JFIGHT1
                                END IF
                                PUT (PX, 174), P(301), OR
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                PUT (PX, 165), PPE, PSET
                                PUT (PX + 10, 165), PPE, PSET
                                PUT (OX, 165), PPE, PSET
                                PUT (PX - 5, 165), PPE, PSET
                                PUT (OX, 165), J(1351), PSET
                        END IF
                        IF OX > PX + 25 THEN
                                FOR PAUSE = 1 TO 700
                                NEXT
                        END IF
                        PUT (OX, 165), PPE, PSET
                        PUT (OX + 17, 165), PPE, PSET
                        PUT (OX, 165), J(1351), PSET
                        IF OX <= PX + 25 THEN
                                PUT (PX, 167), P(1501), PSET
                        END IF
        CASE 91 TO 95
                GOSUB JCHANCEO
                GOTO JSKIPS2
JCHANCEO:
                CHECKDUCKO = 1
                PUT (OX + 10, 165), PPE, PSET
                PUT (OX, 165), PPE, PSET
                PUT (OX, 177), J(451), PSET
RETURN
        CASE IS > 95
                IF FCHECKO < 3 THEN
                        FCHECKO = FCHECKO + 1
                        CHECKDUCKO = 0
                        PUT (OX, 165), PPE, PSET
                        PUT (OX, 165), J(301), PSET
                        OX = OX - 5
                        FOR A = 1 TO OX - 28
                        A$ = INKEY$
                        IF A$ = D$ THEN GOSUB JCHANCE
                        IF OX - 25 - A < 1 THEN
                                OX = 26 + A
                        END IF
                        PUT (OX - 25 - A, 165), FO(1), PSET
                        IF OX - 17 - A < PX + 20 AND CHECKDUCKP = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                F = 1
                                LIFEP 20
                                F = 0
                                IF OWO = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWO
                                        GOSUB CONTINUE
                                        GOTO DUNGEON
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO JFIGHT1
                                END IF
                                PUT (OX - 25 - A, 165), PPE, PSET
                                PUT (OX - 10 - A, 165), PPE, PSET
                                PUT (PX, 165), PPE, PSET
                                PUT (PX, 167), P(451), PSET
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                OX = OX + 5
                                GOTO JSKIPS3
                        END IF
                        NEXT
JSKIPS3:
                        PUT (OX - 25 - A, 165), PPE, PSET
                        PUT (OX - 10 - A, 165), PPE, PSET
                        IF CHECKDUCKP = 0 THEN
                        PUT (PX, 167), P(1501), PSET
                        END IF
                END IF
END SELECT
FOR PAUZ = 1 TO 500
A$ = INKEY$
IF A$ <> "" THEN
        GOTO JSKIPPAUZ
END IF
NEXT
LOOP
THRONEROOM:
CLEAR
  ON ERROR GOTO FIX1D
CLS
DD$ = "A"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP4
FIX1D:
CLEAR
  ON ERROR GOTO FIX2D
DD$ = "B"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP4
FIX2D:
CLEAR
  ON ERROR GOTO BIGOOPS4
DD$ = "C"
OPEN DD$ + ":P.DAT" FOR INPUT AS #1
CLOSE #1
GOTO SKP4
BIGOOPS4:
CLS
SCREEN 7
COLOR 4
CENTER 10, "UH, OH!!!"
BEEP
BEEP
BEEP
SLEEP 1
CENTER 12, "YOU DON'T HAVE THE DATA FILES!"
SLEEP 1
CENTER 14, "NAUGHTY, NAUGHTY!"
SLEEP 4
CLS
END
SKP4:
OPEN DD$ + ":MSINFO.DAT" FOR INPUT AS #1
        INPUT #1, ML$, MR$, D$, K$, P$, F$, B$, S$, NAME$, CHEAT
CLOSE #1
OPONENT = 4
CLS
COLOR 4
COUNT = 3
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
DEF SEG = VARSEG(P(1))
BLOAD DD$ + ":P.DAT", VARPTR(P(1))
DEF SEG
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
DEF SEG = VARSEG(FO(1))
BLOAD DD$ + ":FO.DAT", VARPTR(FO(1))
DEF SEG
COUNT$ = STR$(COUNT)
CENTER 14, COUNT$
COUNT = COUNT - 1
OPEN DD$ + ":MSMAP" FOR INPUT AS #1
        INPUT #1, AAA
CLOSE #1
DIM MAP(1 TO AAA)
DEF SEG = VARSEG(MAP(1))
BLOAD DD$ + ":MSMAP.BAS", VARPTR(MAP(1))
DEF SEG
SCREEN 7, , 1, 0
CLS
CIRCLE (10, 11), 2, 14
LINE (10, 13)-(10, 16), 14
LINE (10, 16)-(8, 20), 14
LINE (10, 16)-(12, 20), 14
LINE (10, 15)-(8, 15), 14
LINE (10, 15)-(12, 15), 14
GET (7, 8)-(13, 21), MANS
CLS
SCREEN 7, , , 1
ROUND = 1
COLOR 14
CENTER 1, "THE THRONEROOM"
PUT (15, 50), MAP, PSET
FOR PP = 1 TO 5
GET (225, 93)-(240, 109), COVER
PUT (225, 93), MANS, OR
FOR PPP = 1 TO 2000
NEXT
PUT (225, 93), COVER, PSET
FOR PPP = 1 TO 2000
NEXT
NEXT
PUT (225, 93), MANS, OR
OPEN DD$ + ":THRONER" FOR INPUT AS #1
        INPUT #1, AAA
CLOSE #1
DIM SHARED THRONER(1 TO AAA)
DEF SEG = VARSEG(THRONER(1))
BLOAD DD$ + ":THRONER", VARPTR(THRONER(1))
DEF SEG
DIM SHARED KM(1650)
DEF SEG = VARSEG(KM(1))
BLOAD DD$ + ":KM.DAT", VARPTR(KM(1))
DEF SEG
KMFIGHT1:
SCREEN 7, , 1, 0
CLS
GET (1, 1)-(20, 34), PPE
CIRCLE (100, 99), 5, 14
LINE (105, 99)-(125, 101), 14
LINE (125, 101)-(140, 99), 14
LINE (125, 101)-(140, 108), 14
LINE (115, 101)-(110, 104), 14
LINE (110, 104)-(117, 106), 14
LINE (115, 100)-(112, 96), 14
LINE (112, 96)-(120, 98), 14
GET (94, 93)-(141, 109), PPDIE2
CLS
COLOR 11
LOCATE 1, 1
PRINT NAME$
LOCATE 2, 1
PRINT "KARATE MASTER"
GET (0, 0)-(LEN(NAME$) * 10, 6), NAMEP
GET (0, 8)-(110, 17), NAMEO
COLOR , 0
CLS
THRONEROOM
STATS
PX = 70
OX = 240
PUT (PX, 167), P(1501), PSET
PUT (OX, 165), KM(1501), PSET
SCREEN 7, , , 1
SLEEP 2
PUT (PX, 167), P(1351), PSET
PUT (OX, 165), KM(1351), PSET
DO
A$ = INKEY$
KMSKIPPAUZ:
SELECT CASE A$
        CASE IS = CHR$(27)
                IF CHEAT = 1 THEN
                        GOTO ENDING
                END IF
        CASE IS = S$
                IF SOUNDT = 1 THEN SOUNDT = 0 ELSE SOUNDT = 1
        CASE IS = P$
                CHECKDUCKP = 0
                PUT (PX, 167), P(751), PSET
                IF PX > OX - 25 THEN
                        IF SOUNDT = 1 THEN
                        PLAY "MBO1T255E32D32C32B32A32"
                        END IF
                        PUT (OX, 165), KM(1201), PSET
                        LIFEO 1
                        IF OWP = 1 THEN
                                RESETV ENDROUND
                                RESETV ROUND
                                RESETV WINS
                                RESETV WINP
                                RESETV OWP
                                GOTO ENDING
                        END IF
                        IF ENDROUND = 1 THEN
                                ENDROUND = 0
                                GOTO KMFIGHT1
                        END IF
                        FOR PAUSE = 1 TO 1000
                        NEXT
                        PUT (OX, 165), KM(1501), PSET
                        PUT (PX, 165), PPE, PSET
                        PUT (PX, 167), P(1351), PSET
                END IF
        CASE IS = ML$
                CHECKDUCKP = 0
                MCHECK = PX
                PUT (PX, 165), PPE, PSET
                IF CHECK = 0 THEN
                        PX = PX - 5
                        IF PX < 1 THEN PX = 1
                        IF PX < 40 THEN PX = 40
                        PUT (PX, 167), P(1201), PSET
                        CHECK = 1
                        GOTO KMSKIP1
                END IF
                IF CHECK = 1 THEN
                        PX = PX - 5
                        IF PX < 1 THEN PX = 1
                        IF PX < 40 THEN PX = 40
                        PUT (PX, 167), P(1351), PSET
                        CHECK = 0
                END IF
KMSKIP1:
        CASE IS = MR$
                CHECKDUCKP = 0
                MCHECK = PX
                PUT (PX, 165), PPE, PSET
                IF CHECK = 0 THEN
                        PX = PX + 5
                        IF PX > OX - 20 THEN PX = OX - 20
                        IF PX > 250 THEN PX = 250
                        PUT (PX, 167), P(1201), PSET
                        CHECK = 1
                        GOTO KMSKIP2
                END IF
                IF CHECK = 1 THEN
                        PX = PX + 5
                        IF PX > OX - 20 THEN PX = OX - 20
                        IF PX > 250 THEN PX = 250
                        PUT (PX, 167), P(1351), PSET
                        CHECK = 0
                END IF
KMSKIP2:
        CASE IS = D$
                GOSUB KMCHANCE
                GOTO KMSKIP2
KMCHANCE:
                CHECKDUCKP = 1
                PUT (PX, 165), PPE, PSET
                PUT (PX, 179), P(1051), PSET
RETURN
        CASE IS = F$
                IF FCHECKP < 3 THEN
                        IF OX - PX > 100 THEN GOSUB KMCHANCEO
                        CHECKDUCKP = 0
                        FCHECKP = FCHECKP + 1
                        PUT (PX, 165), PPE, PSET
                        PUT (PX, 167), P(901), PSET
                        FOR A = 1 TO 285 - PX
                        PUT (PX + 15 + A, 167), FO(326), PSET
                        IF PX + 15 + A > OX - 20 AND CHECKDUCKO = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                F = 1
                                LIFEO 5
                                F = 0
                                IF OWP = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWP
                                        GOTO ENDING
                                        END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO KMFIGHT1
                                END IF
                                PUT (PX + 15 + A, 165), PPE, PSET
                                PUT (OX + 10, 165), PPE, PSET
                                PUT (OX, 165), KM(1201), PSET
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                GOTO KMSKIP3
                        END IF
                        NEXT
KMSKIP3:
                        PUT (PX + 12 + A, 165), PPE, PSET
                        IF PX + 15 + A > OX - 20 AND CHECKDUCKO = 0 THEN
                        PUT (OX, 165), KM(1501), PSET
                        END IF
                END IF
                CASE IS = K$
                        PUT (PX, 165), PPE, PSET
                        IF PX >= OX - 25 AND CHECKDUCKO = 0 THEN
                                PUT (OX, 165), PPE, PSET
                        END IF
                        PUT (PX, 174), P(601), OR
                        IF PX >= OX - 25 AND CHECKDUCKO = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                K = 1
                                LIFEO 3
                                K = 0
                                IF OWP = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWP
                                        GOTO ENDING
                                        END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO KMFIGHT1
                                END IF
                                PUT (OX, 172), KM(1051), OR
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                PUT (OX, 165), PPE, PSET
                                PUT (PX, 165), PPE, PSET
                                PUT (OX + 15, 165), PPE, PSET
                                PUT (PX, 167), P(1351), PSET
                        END IF
                        IF PX < OX - 25 THEN
                                FOR PAUSE = 1 TO 700
                                NEXT
                        END IF
                        PUT (PX, 165), PPE, PSET
                        PUT (PX + 15, 165), PPE, PSET
                        PUT (PX, 167), P(1351), PSET
                        IF PX >= OX - 25 AND CHCECKDUCKO = 0 THEN
                                PUT (OX, 165), KM(1501), PSET
                        ELSE
                                PUT (OX, 165), KM(1351), PSET
                        END IF
        END SELECT
RANDOMIZE TIMER
SNM = INT((RND * 99) + 1)
SELECT CASE SNM
        CASE IS < 35
                        CHECKDUCKO = 0
                        PUT (OX + 10, 165), PPE, PSET
                        PUT (OX, 165), PPE, PSET
                        IF CHECKS = 0 THEN
                        OX = OX - 5
                        IF OX < PX + 20 THEN OX = PX + 20
                        IF OX < 60 THEN OX = 60
                        PUT (OX, 165), KM(601), PSET
                        CHECKS = 1
                        GOTO KMSKIPS1
                        END IF
                        IF CHECKS = 1 THEN
                        OX = OX - 5
                        IF OX < PX + 20 THEN OX = PX + 20
                        IF OX < 60 THEN OX = 60
                        PUT (OX, 165), KM(1351), PSET
                        CHECKS = 0
                        END IF
KMSKIPS1:
        CASE 36 TO 50
                CHECKDUCKO = 0
                PUT (OX + 10, 165), PPE, PSET
                PUT (OX, 165), PPE, PSET
                IF CHECKS = 0 THEN
                        OX = OX + 5
                        IF OX > 270 THEN OX = 270
                        PUT (OX, 165), KM(601), PSET
                        CHECKS = 1
                        GOTO KMSKIPS2
                END IF
                IF CHECKS = 1 THEN
                        OX = OX + 5
                        IF OX > 270 THEN OX = 270
                        PUT (OX, 165), KM(1351), PSET
                CHECKS = 0
                END IF
KMSKIPS2:
        CASE 51 TO 65
                CHECKDUCKO = 0
                IF OX < PX + 25 THEN
                        PUT (OX + 10, 165), PPE, PSET
                        PUT (OX, 165), PPE, PSET
                        PUT (OX, 165), KM(1), PSET
                        IF OX < PX + 25 AND CHECKDUCKP = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                PUT (PX, 167), P(451), PSET
                                LIFEP 5
                                IF OWO = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWO
                                        GOSUB CONTINUE
                                        GOTO THRONEROOM
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO KMFIGHT1
                                END IF
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                PUT (OX, 165), PPE, PSET
                                PUT (OX, 165), KM(1351), PSET
                        END IF
                END IF
        CASE 66 TO 90
                        CHECKDUCKO = 0
                        IF OX <= PX + 25 THEN
                                PUT (OX + 10, 165), PPE, PSET
                                PUT (OX, 165), PPE, PSET
                                PUT (PX, 165), PPE, PSET
                                PUT (OX, 172), KM(151), OR
                                CHECKDUCKP = 0
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                K = 1
                                LIFEP 10
                                K = 0
                                IF OWO = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWO
                                        GOSUB CONTINUE
                                        GOTO THRONEROOM
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO KMFIGHT1
                                END IF
                                PUT (PX, 174), P(301), OR
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                PUT (PX, 165), PPE, PSET
                                PUT (PX + 10, 165), PPE, PSET
                                PUT (OX, 165), PPE, PSET
                                PUT (PX - 5, 165), PPE, PSET
                                PUT (OX, 165), KM(1351), PSET
                        END IF
                        IF OX > PX + 25 THEN
                                FOR PAUSE = 1 TO 700
                                NEXT
                        END IF
                        PUT (OX, 165), PPE, PSET
                        PUT (OX + 17, 165), PPE, PSET
                        PUT (OX, 165), KM(1351), PSET
                        IF OX <= PX + 25 THEN
                                PUT (PX, 167), P(1501), PSET
                        END IF
        CASE 91 TO 95
                GOSUB KMCHANCEO
                GOTO KMSKIPS2
KMCHANCEO:
                CHECKDUCKO = 1
                PUT (OX + 10, 165), PPE, PSET
                PUT (OX, 165), PPE, PSET
                PUT (OX, 177), KM(451), PSET
RETURN
        CASE IS > 95
                        CHECKDUCKO = 0
                        PUT (OX, 165), PPE, PSET
                        PUT (OX, 165), KM(301), PSET
                        OX = OX - 5
                        FOR A = 1 TO OX - 28
                        A$ = INKEY$
                        IF A$ = D$ THEN GOSUB KMCHANCE
                        IF OX - 25 - A < 1 THEN
                                OX = 26 + A
                        END IF
                        PUT (OX - 25 - A, 165), FO(211), PSET
                        IF OX - 17 - A < PX + 20 AND CHECKDUCKP = 0 THEN
                                IF SOUNDT = 1 THEN
                                PLAY "MBO1T255E32D32C32B32A32"
                                END IF
                                F = 1
                                LIFEP 20
                                F = 0
                                IF OWO = 1 THEN
                                        RESETV ENDROUND
                                        RESETV ROUND
                                        RESETV WINS
                                        RESETV WINP
                                        RESETV OWO
                                        GOSUB CONTINUE
                                        GOTO THRONEROOM
                                END IF
                                IF ENDROUND = 1 THEN
                                        ENDROUND = 0
                                        GOTO KMFIGHT1
                                END IF
                                PUT (OX - 25 - A, 165), PPE, PSET
                                PUT (OX - 10 - A, 165), PPE, PSET
                                PUT (PX, 165), PPE, PSET
                                PUT (PX, 167), P(451), PSET
                                FOR PAUSE = 1 TO 1000
                                NEXT
                                OX = OX + 5
                                GOTO KMSKIPS3
                        END IF
                        NEXT
KMSKIPS3:
                        PUT (OX - 25 - A, 165), PPE, PSET
                        PUT (OX - 10 - A, 165), PPE, PSET
                        IF CHECKDUCKP = 0 THEN
                        PUT (PX, 167), P(1501), PSET
                        END IF
END SELECT
FOR PAUZ = 1 TO 500
A$ = INKEY$
IF A$ <> "" THEN
        GOTO KMSKIPPAUZ
END IF
NEXT
LOOP
CONTINUE:
CLS
COLOR 4
CENTER 10, "CONTINUE?"
COUNT = 10
DO
COUNT$ = STR$(COUNT)
IF COUNT = 9 THEN
        LOCATE 12
        PRINT STRING$(40, " ")
END IF
CENTER 12, COUNT$
A$ = INKEY$
IF RIGHT$(UCASE$(A$), 1) = "Y" THEN RETURN
IF RIGHT$(UCASE$(A$), 1) = "N" THEN QUIT
SLEEP 1
COUNT = COUNT - 1
LOOP UNTIL COUNT = 0
QUIT
ENDING:
RUN DD$ + ":ENDING.BAS"
Handler:
        TRY = TRY + 1
        SELECT CASE ERR
                CASE 71
                        IF TRY = 1 THEN GOTO FIX1
                        IF TRY = 2 THEN GOTO FIX2
                CASE 53
                        IF TRY = 1 THEN GOTO FIX1
                        IF TRY = 2 THEN GOTO FIX2
                        IF TRY = 3 THEN GOTO BIGOOPS
        END SELECT

SUB BDIEP
SHARED OX, K, PX, F, A, FCHECKP, FCHECKO, WINS, OWO
WINS = WINS + 1
FCHECKP = 0
FCHECKO = 0
FOR X = 1 TO 1000
NEXT
IF F = 1 THEN PUT (OX - 17 - A, 115), FO(426), XOR
PUT (PX - 8, 115), P(151), PSET
IF K = 1 THEN PUT (OX, 123), B(151), OR
FOR X = 1 TO 1000
NEXT
PUT (PX, 165), PPE, PSET
PUT (PX - 10, 165), PPE, PSET
IF K = 1 THEN PUT (OX, 123), B(151), OR
PUT (PX - 30, 180), PPDIE2, PSET
IF K = 1 THEN PUT (OX, 123), B(151), OR
SLEEP 3
IF WINS = 2 THEN OWO = 1
END SUB

SUB BRIDGE
CIRCLE (50, 50), 20, 14
PAINT (50, 50), 14
LINE (0, 150)-(320, 160), 8, BF
LINE (10, 155)-(0, 165), 8
LINE (20, 155)-(0, 175), 8
PAINT (1, 170), 8
LINE (310, 155)-(320, 165), 8
LINE (300, 155)-(320, 175), 8
PAINT (319, 170), 8
CIRCLE (90, 70), 10, 15
PAINT (90, 70), 15
CIRCLE (100, 80), 10, 15
PAINT (100, 80), 15
CIRCLE (100, 60), 10, 15
PAINT (100, 60), 15
CIRCLE (110, 85), 10, 15
PAINT (110, 85), 15
CIRCLE (110, 55), 10, 15
PAINT (110, 55), 15
CIRCLE (120, 88), 10, 15
PAINT (120, 88), 15
CIRCLE (130, 88), 10, 15
PAINT (135, 88), 15
CIRCLE (140, 85), 10, 15
PAINT (140, 85), 15
CIRCLE (150, 80), 10, 15
PAINT (150, 80), 15
CIRCLE (160, 70), 10, 15
PAINT (160, 70), 15
CIRCLE (150, 60), 10, 15
PAINT (150, 60), 15
CIRCLE (145, 55), 10, 15
PAINT (140, 55), 15
CIRCLE (135, 52), 10, 15
PAINT (135, 52), 15
CIRCLE (125, 52), 10, 15
PAINT (120, 52), 15
PAINT (130, 70), 15
END SUB

SUB BRIGFATALPUNCH
PUT (120, 10), CLOUD, PSET
CIRCLE (180, 20), 10, 14
PAINT (180, 20), 14, 14
PUT (200, 50), PMAN, PSET
LINE (1, 60)-(254, 60), 8
LINE (1, 66)-(235, 66), 8
LINE (1, 60)-(1, 66), 8
LINE (254, 60)-(235, 66), 8
LINE (210, 70)-(210, 160), 8
LINE (210, 70)-(310, 50), 8
LINE (210, 160)-(1, 165), 8
LINE (210, 160)-(310, 165), 8
PAINT (5, 65), 8, 8
LINE (210, 70)-(1, 69), 8
FOR Y = 67 TO 160
SOUND 12000 - (Y - 60) * 100, 1
PUT (150, Y), BMAN, PSET
LINE (210, 70)-(1, 69), 8
LINE (210, 160)-(1, 165), 8
NEXT
PUT (150, 160), BMAN, XOR
PUT (150, 164), BMAND, PSET
FOR X = 1 TO 10
SOUND 1000 - X * 100 + 100, .1
SOUND 8000 - X * 100 + 100, .1
NEXT
FOR Y = 160 TO 155 STEP -1
FOR X = 1 TO 200
NEXT
PUT (150, Y), BMAN2, PSET
LINE (210, 160)-(1, 165), 8
NEXT
FOR X = 1 TO 400
NEXT
FOR Y = 155 TO 160
FOR X = 1 TO 200
NEXT
PUT (150, Y), BMAN2, PSET
LINE (210, 160)-(1, 165), 8
NEXT
PUT (150, 160), BMAN2, XOR
PUT (150, 164), BMAND, PSET
LINE (210, 160)-(1, 165), 8
FOR X = 1 TO 5
SOUND 1000 - X * 100 + 100, .1
SOUND 8000 - X * 100 + 100, .1
NEXT
SLEEP 3
CLS
END SUB

SUB CENTER (L!, C$)
LOCATE L!, 20 - INT(LEN(C$) / 2)
PRINT C$
END SUB

SUB CONTROLS
SHARED ML$, MR$, D$, K$, P$, F$, B$, S$
PRINT "  TYPE IN THE CHARACTER FOR EACH MOVE."
PRINT : PRINT "MOVE LEFT:"
ML$ = INPUT$(1)
PRINT : PRINT "MOVE RIGHT:"
MR$ = INPUT$(1)
PRINT : PRINT "DUCK:"
D$ = INPUT$(1)
PRINT : PRINT "KICK:"
K$ = INPUT$(1)
PRINT : PRINT "PUNCH:"
P$ = INPUT$(1)
PRINT : PRINT "FIREBALL (ONLY USE 3 TIMES PER ROUND):"
F$ = INPUT$(1)
PRINT : PRINT "TOGGLE SOUND ON/OFF:"
S$ = INPUT$(1)
END SUB

SUB DIEB
SHARED OX, K, PX, F, A, FCHECKP, FCHECKO, WINP, OWP
WINP = WINP + 1
FCHECKP = 0
FCHECKO = 0
IF F = 1 THEN PUT (PX + 15 + A, 116), FO(326), XOR
PUT (OX, 115), B(901), PSET
IF K = 1 THEN PUT (PX, 124), P(601), OR
FOR X = 1 TO 1000
NEXT
PUT (OX, 115), PPE, PSET
PUT (OX + 11, 115), PPE, PSET
IF K = 1 THEN PUT (PX, 124), P(601), OR
PUT (OX, 130), B(751), PSET
IF K = 1 THEN PUT (PX, 124), P(601), OR
P = 120
FOR X = 1 TO WINP
PUT (P, 15), FO(111), PRESET
P = P + 15
NEXT
SLEEP 3
IF WINP = 2 THEN OWP = 1
END SUB

SUB DIEJ
SHARED OX, K, PX, F, A, FCHECKP, FCHECKO, WINP, OWP
WINP = WINP + 1
FCHECKP = 0
FCHECKO = 0
IF F = 1 THEN PUT (PX + 15 + A, 167), FO(326), XOR
PUT (OX, 165), J(901), PSET
IF K = 1 THEN PUT (PX, 172), P(601), OR
FOR X = 1 TO 1000
NEXT
PUT (OX, 165), PPE, PSET
PUT (OX + 10, 165), PPE, PSET
IF K = 1 THEN PUT (PX, 172), P(601), OR
PUT (OX, 180), J(751), PSET
IF K = 1 THEN PUT (PX, 172), P(601), OR
P = 120
FOR X = 1 TO WINP
PUT (P, 15), FO(111), PRESET
P = P + 15
NEXT
SLEEP 3
IF WINP = 2 THEN OWP = 1
END SUB

SUB DIEKM
SHARED OX, K, PX, F, A, FCHECKP, FCHECKO, WINP, OWP
WINP = WINP + 1
FCHECKP = 0
FCHECKO = 0
IF F = 1 THEN PUT (PX + 15 + A, 167), FO(326), XOR
PUT (OX, 165), KM(901), PSET
IF K = 1 THEN PUT (PX, 172), P(601), OR
FOR X = 1 TO 1000
NEXT
PUT (OX, 165), PPE, PSET
PUT (OX + 10, 165), PPE, PSET
IF K = 1 THEN PUT (PX, 172), P(601), OR
PUT (OX, 180), KM(751), PSET
IF K = 1 THEN PUT (PX, 172), P(601), OR
P = 120
FOR X = 1 TO WINP
PUT (P, 15), FO(111), PRESET
P = P + 15
NEXT
SLEEP 3
IF WINP = 2 THEN OWP = 1
END SUB

SUB DIEPB
SHARED OX, K, PX, F, A, FCHECKP, FCHECKO, WINS, OWO
WINS = WINS + 1
FCHECKP = 0
FCHECKO = 0
IF F = 1 THEN PUT (OX - 17 - A, 115), FO(426), XOR
PUT (PX - 8, 116), P(151), PSET
IF K = 1 THEN PUT (OX, 122), B(151), OR
FOR X = 1 TO 1000
NEXT
PUT (PX, 116), PPE, PSET
PUT (PX - 10, 116), PPE, PSET
IF K = 1 THEN PUT (OX, 122), B(151), OR
PUT (PX - 30, 130), PPDIE2, PSET
IF K = 1 THEN PUT (OX, 122), B(151), OR
S = 290
FOR X = 1 TO WINS
PUT (S, 15), FO(111), PRESET
S = S + 15
NEXT
SLEEP 3
IF WINS = 2 THEN OWO = 1
END SUB

SUB DIEPJ
SHARED OX, K, PX, F, A, FCHECKP, FCHECKO, WINS, OWO
WINS = WINS + 1
FCHECKP = 0
FCHECKO = 0
IF F = 1 THEN PUT (OX - 25 - A, 165), FO(1), XOR
PUT (PX - 8, 167), P(151), PSET
IF K = 1 THEN PUT (OX, 172), J(151), OR
FOR X = 1 TO 1000
NEXT
PUT (PX, 165), PPE, PSET
PUT (PX - 10, 165), PPE, PSET
IF K = 1 THEN PUT (OX, 172), J(151), OR
PUT (PX - 30, 180), PPDIE2, PSET
IF K = 1 THEN PUT (OX, 172), J(151), OR
S = 290
FOR X = 1 TO WINS
PUT (S, 15), FO(111), PRESET
S = S + 15
NEXT
SLEEP 3
IF WINS = 2 THEN OWO = 1
END SUB

SUB DIEPKM
SHARED OX, K, PX, F, A, FCHECKP, FCHECKO, WINS, OWO
WINS = WINS + 1
FCHECKP = 0
FCHECKO = 0
IF F = 1 THEN PUT (OX - 25 - A, 165), FO(1), XOR
PUT (PX - 8, 165), P(151), PSET
IF K = 1 THEN PUT (OX, 172), KM(151), OR
FOR X = 1 TO 1000
NEXT
PUT (PX, 165), PPE, PSET
PUT (PX - 10, 165), PPE, PSET
IF K = 1 THEN PUT (OX, 172), KM(151), OR
PUT (PX - 30, 180), PPDIE2, PSET
IF K = 1 THEN PUT (OX, 172), KM(151), OR
S = 290
FOR X = 1 TO WINS
PUT (S, 15), FO(111), PRESET
S = S + 15
NEXT
SLEEP 3
IF WINS = 2 THEN OWO = 1
END SUB

SUB DIEPS
SHARED OX, K, PX, F, A, FCHECKP, FCHECKO, WINS, OWO
WINS = WINS + 1
FCHECKP = 0
FCHECKO = 0
IF F = 1 THEN PUT (OX - 17 - A, 165), FO(426), XOR
PUT (PX - 8, 165), P(151), PSET
IF K = 1 THEN PUT (OX, 173), S(151), OR
FOR X = 1 TO 1000
NEXT
PUT (PX, 165), PPE, PSET
PUT (PX - 10, 165), PPE, PSET
IF K = 1 THEN PUT (OX, 173), S(151), OR
PUT (PX - 30, 180), PPDIE2, PSET
IF K = 1 THEN PUT (OX, 173), S(151), OR
S = 290
FOR X = 1 TO WINS
PUT (S, 15), FO(111), PRESET
S = S + 15
NEXT
SLEEP 3
IF WINS = 2 THEN OWO = 1
END SUB

SUB DIES
SHARED OX, K, PX, F, A, FCHECKP, FCHECKO, WINP, OWP
WINP = WINP + 1
FCHECKP = 0
FCHECKO = 0
PUT (OX, 165), PPE, PSET
IF F = 1 THEN PUT (PX + 15 + A, 165), FO(326), XOR
PUT (OX, 165), S(901), PSET
IF K = 1 THEN PUT (PX, 173), P(601), OR
FOR X = 1 TO 1000
NEXT
PUT (OX, 165), PPE, PSET
PUT (OX + 10, 165), PPE, PSET
IF K = 1 THEN PUT (PX, 173), P(601), OR
PUT (OX, 180), S(751), PSET
IF K = 1 THEN PUT (PX, 173), P(601), OR
P = 120
FOR X = 1 TO WINP
PUT (P, 15), FO(111), PRESET
P = P + 15
NEXT
SLEEP 3
IF WINP = 2 THEN OWP = 1
END SUB

SUB DUNGEON
CLS
LINE (49, 50)-(60, 52), 8, BF
LINE (53, 52)-(56, 58), 8, BF
LINE (51, 49)-(53, 45), 4
LINE (53, 45)-(54, 47), 4
LINE (54, 47)-(55, 45), 4
LINE (55, 45)-(57, 49), 4
LINE (51, 49)-(57, 49), 4
PAINT (55, 48), 4
LINE (54, 49)-(56, 49), 14
LINE (54, 49)-(55, 48), 14
DIM LIGHT(50)
GET (48, 44)-(61, 59), LIGHT
CLS
CIRCLE (20, 20), 5, 15
LINE (20, 25)-(20, 35), 15
LINE (20, 35)-(18, 45), 15
LINE (20, 35)-(22, 45), 15
LINE (20, 30)-(12, 22), 15
LINE (20, 30)-(28, 22), 15
LINE (12, 22)-(12, 15), 15
LINE (28, 22)-(28, 15), 15
LINE (10, 16)-(14, 17), 8, BF
LINE (26, 16)-(30, 17), 8, BF
DIM SK(200)
GET (11, 14)-(31, 46), SK
CLS
LINE (65, 30)-(100, 40), 8, BF
LINE (195, 30)-(230, 40), 8, BF
LINE (70, 40)-(95, 120), 8, BF
LINE (65, 120)-(100, 130), 8, BF
LINE (200, 40)-(225, 120), 8, BF
LINE (195, 120)-(230, 130), 8, BF
LINE (70, 40)-(95, 40), 0
LINE (70, 120)-(95, 120), 0
LINE (200, 40)-(225, 40), 0
LINE (200, 120)-(225, 120), 0
PUT (20, 60), LIGHT
PUT (260, 60), LIGHT
PUT (17, 90), SK
PUT (257, 90), SK
LINE (120, 70)-(170, 130), 8, BF
LINE (130, 70)-(130, 130), 0
LINE (140, 70)-(140, 130), 0
LINE (150, 70)-(150, 130), 0
LINE (160, 70)-(160, 130), 0
LINE (1, 130)-(300, 130), 8
END SUB

SUB FOREST
LINE (1, 151)-(320, 151), 2
LINE (20, 50)-(50, 150), 6, BF
LINE (100, 50)-(130, 150), 6, BF
LINE (180, 50)-(210, 150), 6, BF
LINE (260, 50)-(290, 150), 6, BF
CIRCLE (5, 40), 10, 2
PAINT (5, 40), 2
CIRCLE (15, 45), 10, 2
PAINT (15, 45), 2
CIRCLE (25, 47), 10, 2
PAINT (30, 47), 2
CIRCLE (35, 50), 10, 2
PAINT (35, 50), 2
CIRCLE (45, 47), 10, 2
PAINT (45, 47), 2
CIRCLE (55, 45), 10, 2
PAINT (60, 45), 2
CIRCLE (65, 40), 10, 2
PAINT (65, 40), 2
CIRCLE (75, 35), 10, 2
PAINT (75, 35), 2
CIRCLE (85, 40), 10, 2
PAINT (90, 40), 2
CIRCLE (95, 45), 10, 2
PAINT (95, 45), 2
CIRCLE (105, 47), 10, 2
PAINT (110, 47), 2
CIRCLE (115, 50), 10, 2
PAINT (115, 50), 2
CIRCLE (125, 47), 10, 2
PAINT (125, 47), 2
CIRCLE (135, 45), 10, 2
PAINT (140, 45), 2
CIRCLE (145, 40), 10, 2
PAINT (145, 40), 2
CIRCLE (155, 35), 10, 2
PAINT (155, 35), 2
CIRCLE (165, 40), 10, 2
PAINT (170, 40), 2
CIRCLE (175, 45), 10, 2
PAINT (175, 45), 2
CIRCLE (185, 47), 10, 2
PAINT (190, 47), 2
CIRCLE (195, 50), 10, 2
PAINT (195, 50), 2
CIRCLE (205, 47), 10, 2
PAINT (205, 47), 2
CIRCLE (215, 45), 10, 2
PAINT (220, 45), 2
CIRCLE (225, 40), 10, 2
PAINT (225, 40), 2
CIRCLE (235, 35), 10, 2
PAINT (235, 35), 2
CIRCLE (245, 40), 10, 2
PAINT (250, 40), 2
CIRCLE (255, 45), 10, 2
PAINT (255, 45), 2
CIRCLE (265, 47), 10, 2
PAINT (270, 47), 2
CIRCLE (275, 50), 10, 2
PAINT (275, 50), 2
CIRCLE (285, 47), 10, 2
PAINT (285, 47), 2
CIRCLE (295, 45), 10, 2
PAINT (300, 45), 2
CIRCLE (305, 40), 10, 2
PAINT (305, 40), 2
CIRCLE (315, 35), 10, 2
PAINT (315, 35), 2
PAINT (1, 1), 2
END SUB

SUB INSTRUCTIONS
CLS
LOCATE 2, 6
PRINT "WELCOME TO MORTAL STICKBAT!"
PRINT : PRINT
PRINT "     This is game in which you are a"
PRINT "stickman fighter entered in a karate"
PRINT "contest. If you win the contest, then"
PRINT "you attain the title of SUPREME STICKBAT"
PRINT "WARRIOR. (Woopie.)"
PRINT : PRINT "     To continue through the tournament,"
PRINT "you must win two out of three rounds"
PRINT "against your opponent. There are three"
PRINT "enemies you must defeat before you can"
PRINT "compete in the final round against the"
PRINT "Karate Master."
SPACEBAR
CLS
LOCATE 2, 6
PRINT "SOME THINGS YOU SHOULD KNOW:"
PRINT : PRINT : PRINT : PRINT
PRINT "     When fighting, you can only use up"
PRINT "to three fireballs per round."
PRINT : PRINT "     There are some secret moves you can"
PRINT "do during the fight. To find out what"
PRINT "they are, hold 'ALT' and type in 2"
PRINT "numbers. Certain numbers will make your"
PRINT "guy do special moves!"
LOCATE 19, 15
PRINT "GOOD LUCK!"
SPACEBAR
END SUB

SUB LIFEO (LO!)
SHARED LOO, LOP, ENDROUND, ROUND, K, PX, F, A, OWP, OPONENT
LOO = LOO + LO!
IF LOO > 138 THEN LOO = 138
LINE (175, 4)-(175 + LOO, 12), 4, BF
IF LOO = 138 THEN
        SELECT CASE OPONENT
                CASE IS = 1
                        DIES
                CASE IS = 2
                        DIEB
                CASE IS = 3
                        DIEJ
                CASE IS = 4
                        DIEKM
        END SELECT
        ROUND = ROUND + 1
        ENDROUND = 1
        LOO = 0
        LOP = 0
END IF
END SUB

SUB LIFEP (LP!)
SHARED LOP, LOO, ROUND, ENDROUND, OWO, OPONENT
LOP = LOP + LP!
IF LOP > 138 THEN LOP = 138
LINE (143, 4)-(143 - LOP, 12), 4, BF
IF LOP = 138 THEN
        SELECT CASE OPONENT
                CASE 1
                        DIEPS
                CASE 2
                        DIEPB
                CASE 3
                        DIEPJ
                CASE 4
                        DIEPKM
        END SELECT
        ROUND = ROUND + 1
        ENDROUND = 1
        LOO = 0
        LOP = 0
END IF
END SUB

SUB MENU
LOCATE 18, 14
PRINT "START"
LOCATE 20, 14
PRINT "INSTRUCTIONS"
LOCATE 22, 14
PRINT "QUIT"
END SUB

SUB QUIT
CLS
CIRCLE (150, 100), 50, 4
LINE (175, 63)-(125, 137), 4
PAINT (145, 100), 4, 4
SLEEP 1
LOCATE 13, 15
PRINT "G"
SLEEP 1
LOCATE 13, 16
PRINT "A"
SLEEP 1
LOCATE 13, 17
PRINT "M"
SLEEP 1
LOCATE 13, 18
PRINT "E"
SLEEP 1
LOCATE 13, 20
PRINT "O"
SLEEP 1
LOCATE 13, 21
PRINT "V"
SLEEP 1
LOCATE 13, 22
PRINT "E"
SLEEP 1
LOCATE 13, 23
PRINT "R"
SLEEP 3
END
END SUB

SUB RESETV (V!)
V! = 0
END SUB

SUB SPACEBAR
LOCATE 23, 5
PRINT "PRESS SPACEBAR TO CONTINUE."
LUPE:
A$ = INPUT$(1)
IF A$ <> " " THEN GOTO LUPE
END SUB

SUB STATS
SHARED NAMEP, WINP, WINS, FSIGNAL
LINE (0, 1)-(319, 30), 15, BF
LINE (0, 0)-(319, 0), 15
LINE (4, 3)-(144, 13), 0, B
LINE (174, 3)-(314, 13), 0, B
PAINT (9, 5), 14, 0
PAINT (176, 5), 14, 0
PUT (4, 18), NAMEP, PRESET
PUT (174, 18), NAMEO, PRESET
IF WINP > 0 THEN
P = 119
FOR X = 1 TO WINP
PUT (P - 1, 15), FO(111), PRESET
P = P + 15
NEXT
END IF
IF WINS > 0 THEN
S = 289
FOR X = 1 TO WINS
PUT (S - 1, 15), FO(111), PRESET
S = S + 15
NEXT
END IF
END SUB

SUB THRONEROOM
PUT (1, 30), THRONER, PSET
CIRCLE (144, 5), 60, 1
PAINT (144, 5), 1
CIRCLE (44, 5), 70, 1
PAINT (44, 5), 1
CIRCLE (244, 5), 70, 1
PAINT (244, 5), 1
CIRCLE (144, 5), 50, 4
PAINT (144, 5), 4
CIRCLE (44, 5), 60, 4
PAINT (44, 5), 4
CIRCLE (244, 5), 60, 4
PAINT (244, 5), 4
CIRCLE (144, 5), 40, 1
PAINT (144, 5), 1
CIRCLE (44, 5), 50, 1
PAINT (44, 5), 1
CIRCLE (244, 5), 50, 1
PAINT (244, 5), 1
CIRCLE (144, 5), 30, 4
PAINT (144, 5), 4
CIRCLE (44, 5), 40, 4
PAINT (44, 5), 4
CIRCLE (244, 5), 40, 4
PAINT (244, 5), 4
CIRCLE (144, 5), 20, 1
PAINT (144, 5), 1
CIRCLE (44, 5), 30, 1
PAINT (44, 5), 1
CIRCLE (244, 5), 30, 1
PAINT (244, 5), 1
END SUB

