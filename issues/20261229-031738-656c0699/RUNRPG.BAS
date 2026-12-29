DECLARE SUB switch ()
DECLARE SUB loadGs ()
DECLARE SUB announceChange ()
DECLARE SUB center (l!, c$)
DECLARE SUB checkTime ()
DECLARE SUB updateClock ()
DECLARE SUB checkmv (a!)
DECLARE SUB drawman ()
DECLARE SUB manput ()
DECLARE SUB newMain (file$)
DECLARE SUB drawscreen ()
DECLARE SUB newWorld (file$)
DECLARE SUB drawgrids ()
DECLARE SUB drawmini ()
DECLARE SUB erasemini ()
DECLARE SUB stats ()
DECLARE SUB initvars ()
DECLARE SUB loadgame ()
DECLARE SUB getinput ()
CLS
SCREEN 13

TYPE worldtype
  wname AS STRING * 8
  sizex AS INTEGER
  sizey AS INTEGER
  startx AS INTEGER
  starty AS INTEGER
END TYPE

TYPE character
  cname AS STRING * 12
  maxhp AS INTEGER
  curhp AS INTEGER
  maxmp AS INTEGER
  curmp AS INTEGER
  picright AS STRING * 12
  picleft AS STRING * 12
  picup AS STRING * 12
  picdown AS STRING * 12
  pichappy AS STRING * 12
  picsad AS STRING * 12
  picsurprised AS STRING * 12
  picvictory AS STRING * 12
  ctype AS INTEGER
  level AS INTEGER
  exppnts AS INTEGER
  attack AS INTEGER
  defend AS INTEGER
  luck AS INTEGER
  speed AS INTEGER
END TYPE

TYPE objekt
  oname AS STRING * 10
  pic1 AS STRING * 8
  pic2 AS STRING * 8
  pic3 AS STRING * 8
  pic4 AS STRING * 8
  ctype AS INTEGER
END TYPE

DIM SHARED main AS character, enemy AS character
DIM SHARED obj AS objekt
DIM SHARED world AS worldtype
DIM SHARED mapname$, worldname$, infoFile$, default$
DIM SHARED worldmap(20, 20)  AS STRING
DIM SHARED map(10, 10) AS STRING
DIM SHARED tilelist(200) AS STRING
DIM SHARED curpic$, checkmove, tmposx, tmposy
DIM SHARED wposx, wposy, mposx, mposy, statlocx, statlocy, mstartx, mstarty
DIM SHARED tile(1 TO 1000), man(1 TO 1000), g1(1 TO 1000), g2(1 TO 1000), g3(1 TO 1000)
DIM SHARED viewx, viewy, vieww, viewl, statx, staty, statw, statl, clkx, clky
DIM SHARED minix, miniy, miniw, minil, tmpx, tmpy, tilesinlist, invisibleColor
DIM SHARED sqrdir$, mapdir$, wlddir$, chrdir$, nfodir$, gLen, ndefault$
DIM SHARED dayNightSwitch, switchTime$, curTime$, tmex, tmey, day, dayCycleSecs
DIM SHARED colX, newCol, curCol, colChk, prevX, gtmex, gtmey, timx, timy
DIM SHARED UP, DOWN, LEFT, RIGHT, lastFacing

default$ = "DEFAULT"
ndefault$ = "NDEFAULT"
sqrdir$ = "sqrs\"
mapdir$ = "maps\"
wlddir$ = "worlds\"
chrdir$ = "chars\"
nfodir$ = "infos\"
dayNightSwitch = 0
switchTime$ = TIME$
curTime$ = TIME$
gLen = 36
UP = 201
DOWN = 202
LEFT = 203
RIGHT = 204
lastFacing = DOWN

loadGs

loadgame

initvars
drawgrids
drawscreen
mposx = mstartx - 1
mposy = mstarty - 1
drawman
drawmini
stats

tmposx = mposx
tmposy = mposy

DO

DO
curTime$ = TIME$
LINE (minix + (wposx - 1) * 5, miniy + (wposy - 1) * 4)-(minix + (wposx) * 5, miniy + (wposy) * 4), 14, B
LOCATE 1, 1
checkTime
IF dayNightSwitch = 1 THEN
  switch
  switchTime$ = TIME$
  dayNightSwitch = 0
  prevX = 0
END IF
updateClock

a$ = UCASE$(INKEY$)
LOOP UNTIL a$ <> ""

tmposx = mposx
tmposy = mposy

SELECT CASE a$
  CASE CHR$(0) + "H" 'up
    checkmove = mposy - 1
    checkmv 1
    IF checkmove = 1 THEN
      mposy = mposy - 1
      IF mposy < 0 THEN
        LINE (minix + (wposx - 1) * 5, miniy + (wposy - 1) * 4)-(minix + (wposx) * 5, miniy + (wposy) * 4), 28, B
        wposy = wposy - 1
        IF wposy < 1 THEN
          wposy = world.sizey
        END IF
        mposy = 9
      END IF
    END IF
    curpic$ = main.picup
    lastFacing = UP
  CASE CHR$(0) + "P" 'down
    checkmove = mposy + 1
    checkmv 2
    IF checkmove = 1 THEN
      mposy = mposy + 1
      IF mposy > 9 THEN
        LINE (minix + (wposx - 1) * 5, miniy + (wposy - 1) * 4)-(minix + (wposx) * 5, miniy + (wposy) * 4), 28, B
        wposy = wposy + 1
        IF wposy > world.sizey THEN
          wposy = 1
        END IF
        mposy = 0
      END IF
    END IF
    curpic$ = main.picdown
    lastFacing = DOWN
  CASE CHR$(0) + "K" 'left
    checkmove = mposx - 1
    checkmv 3
    IF checkmove = 1 THEN
      mposx = mposx - 1
      IF mposx < 0 THEN
        LINE (minix + (wposx - 1) * 5, miniy + (wposy - 1) * 4)-(minix + (wposx) * 5, miniy + (wposy) * 4), 28, B
        wposx = wposx - 1
        IF wposx < 1 THEN
          wposx = world.sizex
        END IF
        mposx = 9
      END IF
    END IF
    curpic$ = main.picleft
    lastFacing = LEFT
  CASE CHR$(0) + "M" 'right
    checkmove = mposx + 1
    checkmv 4
    IF checkmove = 1 THEN
      mposx = mposx + 1
      IF mposx > 9 THEN
        LINE (minix + (wposx - 1) * 5, miniy + (wposy - 1) * 4)-(minix + (wposx) * 5, miniy + (wposy) * 4), 28, B
        wposx = wposx + 1
        IF wposx > world.sizex THEN
          wposy = 1
        END IF
        mposx = 0
      END IF
    END IF
    curpic$ = main.picright
    lastFacing = RIGHT
  CASE CHR$(27)
    RUN "launcher"
END SELECT

IF checkmove = 1 THEN
  IF (ABS(tmposx - mposx) <= 1 AND ABS(tmposy - mposy) <= 1) THEN
    IF map(tmposx, tmposy) <> "" AND map(tmposx, tmposy) <> "********" THEN

      DEF SEG = VARSEG(tile(1))
      BLOAD sqrdir$ + map(tmposx, tmposy), VARPTR(tile(1))
      DEF SEG

      PUT (viewx + tmposx * 16 + 1, viewy + tmposy * 16 + 1), tile, PSET

    ELSE

      LINE (viewx + tmposx * 16 + 1, viewy + tmposy * 16 + 1)-(viewx + (tmposx + 1) * 16, viewy + (tmposy + 1) * 16), 0, BF
 
    END IF
  ELSE
    drawscreen
  END IF
  drawman
  stats
END IF

LOOP

SUB announceChange

center 11, SPACE$(17)
IF day = 0 THEN
  center 12, "  GOOD MORNING!  "
ELSE
  center 12, "   GOOD NIGHT!   "
END IF
center 13, SPACE$(17)

a$ = INPUT$(1)

END SUB

SUB center (l!, c$)

LOCATE l!, 20 - INT(LEN(c$) / 2)
PRINT c$

END SUB

SUB checkmv (a)

SELECT CASE a
  CASE 1 'up
    IF mposy > 0 THEN
      test$ = map(mposx, mposy - 1)
    ELSE
      IF wposy > 1 THEN
        IF worldmap(wposx, wposy - 1) <> "" THEN
          OPEN mapdir$ + worldmap(wposx, wposy - 1) FOR INPUT AS #1
        ELSE
          GOTO avoidErr1:
        END IF
      ELSE
        IF worldmap(wposx, world.sizey) <> "" THEN
          OPEN mapdir$ + worldmap(wposx, world.sizey) FOR INPUT AS #1
        ELSE
          GOTO avoidErr1
        END IF
      END IF
        FOR x = 0 TO mposx
          FOR y = 0 TO 9
            INPUT #1, test$
          NEXT
        NEXT
      CLOSE #1
    END IF
avoidErr1:
    checkmove = 0
    x = 0
    DO
      IF UCASE$(tilelist(x)) + ".SQR" = UCASE$(test$) THEN checkmove = 1
      x = x + 1
    LOOP UNTIL x >= tilesinlist OR checkmove = 1
  CASE 2 'down
    IF mposy < 9 THEN
      test$ = UCASE$(map(mposx, mposy + 1))
    ELSE
      IF wposy < world.sizey THEN
        IF worldmap(wposx, wposy + 1) <> "" THEN
          OPEN mapdir$ + worldmap(wposx, wposy + 1) FOR INPUT AS #1
        ELSE
          GOTO avoidErr2
        END IF
      ELSE
        IF worldmap(wposx, 1) <> "" THEN
          OPEN mapdir$ + worldmap(wposx, 1) FOR INPUT AS #1
        ELSE
          GOTO avoidErr2
        END IF
      END IF
        FOR x = 0 TO mposx - 1
          FOR y = 0 TO 9
            INPUT #1, test$
          NEXT
        NEXT
        INPUT #1, test$
      CLOSE #1
    END IF
avoidErr2:
    checkmove = 0
    x = 0
    DO
      IF UCASE$(tilelist(x)) + ".SQR" = UCASE$(test$) THEN checkmove = 1
      x = x + 1
    LOOP UNTIL x = tilesinlist OR checkmove = 1
  CASE 3 'left
    IF mposx > 0 THEN
      test$ = UCASE$(map(mposx - 1, mposy))
    ELSE
      IF wposx > 1 THEN
        IF worldmap(wposx - 1, wposy) <> "" THEN
          OPEN mapdir$ + worldmap(wposx - 1, wposy) FOR INPUT AS #1
        ELSE
         GOTO avoidErr3
        END IF
      ELSE
        IF (worldmap(world.sizex, wposy) <> "") THEN
          OPEN mapdir$ + worldmap(world.sizex, wposy) FOR INPUT AS #1
        ELSE
          GOTO avoidErr3
        END IF
      END IF
        FOR x = 0 TO 8
          FOR y = 0 TO 9
            INPUT #1, test$
          NEXT
        NEXT
        FOR y = 0 TO mposy
          INPUT #1, test$
        NEXT
      CLOSE #1
    END IF
avoidErr3:
    checkmove = 0
    x = 0
    DO
      IF UCASE$(tilelist(x)) + ".SQR" = UCASE$(test$) THEN checkmove = 1
      x = x + 1
    LOOP UNTIL x = tilesinlist OR checkmove = 1
  CASE 4 'right
    IF mposx < 9 THEN
      test$ = UCASE$(map(mposx + 1, mposy))
    ELSE
      IF wposx < world.sizex THEN
        IF worldmap(wposx + 1, wposy) <> "" THEN
          OPEN mapdir$ + worldmap(wposx + 1, wposy) FOR INPUT AS #1
        ELSE
          GOTO avoidErr4
        END IF
      ELSE
        IF worldmap(1, wposy) <> "" THEN
          OPEN mapdir$ + worldmap(1, wposy) FOR INPUT AS #1
        ELSE
          GOTO avoidErr4
        END IF
      END IF
        FOR y = 0 TO mposy
          INPUT #1, test$
        NEXT
      CLOSE #1
    END IF
avoidErr4:
    checkmove = 0
    x = 0
    DO
      IF UCASE$(tilelist(x)) + ".SQR" = UCASE$(test$) THEN checkmove = 1
      x = x + 1
    LOOP UNTIL x = tilesinlist OR checkmove = 1
END SELECT

END SUB

SUB checkTime

fmin = VAL(MID$(switchTime$, 4, 2))
cmin = VAL(MID$(curTime$, 4, 2))
fsec = VAL(MID$(switchTime$, 7, 2))
csec = VAL(MID$(curTime$, 7, 2))

ft = fmin * 60 + fsec
ct = cmin * 60 + csec

IF (ct - ft) > dayCycleSecs THEN dayNightSwitch = 1

END SUB

SUB drawgrids

FOR x = 0 TO 7
  LINE (viewx - x, viewy - x)-(viewx + vieww + x, viewy + viewl + x), 28 - x, B
NEXT

FOR x = 0 TO 7
  LINE (statx - x, staty - x)-(statx + statw + x, staty + statl + x), 28 - x, B
NEXT

PUT (gtmex, gtmey), g1, PSET
PUT (gtmex + 16, gtmey), g2, PSET
PUT (gtmex + 32, gtmey), g3, PSET

END SUB

SUB drawman

DEF SEG = VARSEG(man(1))
BLOAD sqrdir$ + curpic$, VARPTR(man(1))
DEF SEG

PUT (tmpx, tmpy), man, PSET

manput

END SUB

SUB drawmini

erasemini

FOR x = 0 TO 7
  LINE (minix - x, miniy - x)-(minix + miniw + x, miniy + minil + x), 28 - x, B
NEXT

FOR x = 0 TO 19
  FOR y = 0 TO 19
    LINE (minix + x * 5, miniy + y * 4)-(minix + (x + 1) * 5, miniy + (y + 1) * 4), 28, B
  NEXT
NEXT
   
FOR x = 0 TO 19
  FOR y = 0 TO 19
    IF worldmap(x + 1, y + 1) <> "" THEN
      LINE (minix + x * 5 + 1, miniy + y * 4 + 1)-(minix + (x + 1) * 5 - 1, miniy + (y + 1) * 4 - 1), 31, BF
    ELSE
      LINE (minix + x * 5 + 1, miniy + y * 4 + 1)-(minix + (x + 1) * 5 - 1, miniy + (y + 1) * 4 - 1), 0, BF
    END IF
  NEXT
NEXT
                                   
LINE (minix + (world.startx - 1) * 5 + 1, miniy + (world.starty - 1) * 4 + 1)-(minix + world.startx * 5 - 1, miniy + world.starty * 4 - 1), 4, BF
                                   


END SUB

SUB drawscreen

FOR x = 1 TO 10
  FOR x = 1 TO 10
    map(x, y) = ""
  NEXT
NEXT

IF worldmap(wposx, wposy) <> "" THEN

OPEN mapdir$ + worldmap(wposx, wposy) FOR INPUT AS #1
  FOR x = 0 TO 9
    FOR y = 0 TO 9
      INPUT #1, map(x, y)
    NEXT
  NEXT
  INPUT #1, mstartx, mstarty
CLOSE #1

FOR x = 0 TO 9
  FOR y = 0 TO 9
    IF map(x, y) <> "" AND map(x, y) <> "********" THEN

      DEF SEG = VARSEG(tile(1))
      map(x, y) = RTRIM$(map(x, y))
      IF INSTR(map(x, y), ".") = 0 THEN
        map(x, y) = map(x, y) + ".SQR"
      END IF
      BLOAD sqrdir$ + map(x, y), VARPTR(tile(1))
      DEF SEG

      PUT (viewx + x * 16 + 1, viewy + y * 16 + 1), tile, PSET

    ELSE

      LINE (viewx + x * 16 + 1, viewy + y * 16 + 1)-(viewx + (x + 1) * 16, viewy + (y + 1) * 16), 0, BF
   
    END IF
  NEXT
NEXT

ELSE

FOR x = 0 TO 9
  FOR y = 0 TO 9
    LINE (viewx + x * 16 + 1, viewy + y * 16 + 1)-(viewx + (x + 1) * 16, viewy + (y + 1) * 16), 0, BF
  NEXT
NEXT

END IF

END SUB

SUB erasemini

LINE (minix + (world.startx - 1) * 5 + 1, miniy + (world.starty - 1) * 4 + 1)-(minix + world.startx * 5 - 1, miniy + world.starty * 4 - 1), 0, BF

LINE (minix + posx * 5, miniy + posy * 4)-(minix + (posx + 1) * 5, miniy + (posy + 1) * 4), 28, B

END SUB

SUB getinput

END SUB

SUB initvars

viewx = 14
viewy = 19
vieww = 161
viewl = 161
statx = 199
staty = 15
statw = 100
statl = 89
minix = 199
miniy = 111
miniw = 100
minil = 80
tmpx = statx + 1
tmpy = staty + 1
invisibleColor = 0
tmex = 210
tmey = 90
gtmex = tmex - 5
gtmey = tmey - 6
day = 1
timx = 33
timy = 12
dayCycleSecs = 20
clkx = 29
clky = 11

statlocx = 10
statlocy = 3

curpic$ = main.picright$

END SUB

SUB loadgame

'list game files

LOCATE 1, 1
INPUT "Game Name (Enter for default):"; infoFile$
CLS

IF infoFile$ <> "" THEN

OPEN nfodir$ + infoFile$ + ".nfo" FOR INPUT AS #1

CLOSE #1

ELSE

newMain chrdir$ + default$ + ".man"
newWorld wlddir$ + default$ + ".wld"

END IF

END SUB

SUB loadGs


DEF SEG = VARSEG(g1(1))
BLOAD sqrdir$ + "gauge1.sqr", VARPTR(g1(1))
DEF SEG
DEF SEG = VARSEG(g2(1))
BLOAD sqrdir$ + "gauge2.sqr", VARPTR(g2(1))
DEF SEG
DEF SEG = VARSEG(g3(1))
BLOAD sqrdir$ + "gauge3.sqr", VARPTR(g3(1))
DEF SEG

END SUB

SUB manput

FOR x = 0 TO 15
  FOR y = 0 TO 15
    c = POINT(tmpx + x, tmpy + y)
    IF c <> invisibleColor THEN
      PSET (viewx + (mposx * 16) + x + 1, viewy + (mposy * 16) + y + 1), c
    END IF
  NEXT
NEXT

END SUB

SUB newMain (file$)

OPEN file$ FOR INPUT AS #1
  INPUT #1, main.ctype, main.cname, main.maxhp, main.curhp, main.maxmp, main.curmp
  INPUT #1, main.picright, main.picleft, main.picup, main.picdown
  INPUT #1, main.pichappy, main.picsad, main.picsurprised, main.picvictory
  INPUT #1, main.level, main.exppnts, main.attack, main.defend
  INPUT #1, main.luck, main.speed, tilesinlist
  FOR x = 0 TO tilesinlist - 1
    INPUT #1, tilelist(x)
  NEXT
CLOSE #1

END SUB

SUB newWorld (file$)

OPEN file$ FOR INPUT AS #1

  INPUT #1, world.wname, world.sizex, world.sizey, world.startx, world.starty
  FOR x = 1 TO world.sizex
    FOR y = 1 TO world.sizey
      INPUT #1, worldmap(x, y)
    NEXT
  NEXT

  IF dayNightSwitch = 0 THEN
    wposx = world.startx
    wposy = world.starty
  END IF

CLOSE #1

END SUB

SUB stats
'Note: max$length = 12 chars

'LOCATE statlocy, statlocx
'PRINT "World Name:"
'LOCATE statlocy + 1, statlocx
'PRINT world.wname
'LOCATE statlocy + 3, statlocx
'PRINT "Map Name:"
'PRINT worldMap(posx + 1, posy + 1)
'LOCATE statlocy + 6, statlocx
'PRINT "Map Loc:"
'LOCATE statlocy + 7, statlocx
'PRINT LTRIM$(RTRIM$(STR$(posx + 1))) + "," + LTRIM$(RTRIM$(STR$(posy + 1)))
'LOCATE statlocy + 9, statlocx
'PRINT "Start Loc:"
'LOCATE statlocy + 10, statlocx
'PRINT LTRIM$(RTRIM$(STR$(world.startx))) + "," + LTRIM$(RTRIM$(STR$(world.starty)))
LOCATE timy, timx
IF day = 1 THEN
  PRINT "DAY"
ELSE
  PRINT "NIGHT"
END IF


END SUB

SUB switch

'announceChange

IF day = 1 THEN

  day = 0

  IF infoFile$ <> "" THEN

    OPEN nfodir$ + infoFile$ + ".nfo" FOR INPUT AS #1

    CLOSE #1

  ELSE

    newMain chrdir$ + ndefault$ + ".man"
    newWorld wlddir$ + ndefault$ + ".wld"

  END IF

ELSE

  day = 1
 
  IF infoFile$ <> "" THEN

    OPEN nfodir$ + infoFile$ + ".nfo" FOR INPUT AS #1

    CLOSE #1

  ELSE

    newMain chrdir$ + default$ + ".man"
    newWorld wlddir$ + default$ + ".wld"

  END IF

END IF

CLS
SELECT CASE lastFacing
  CASE UP
    curpic$ = main.picup
  CASE DOWN
    curpic$ = main.picdown
  CASE LEFT
    curpic$ = main.picleft
  CASE RIGHT
    curpic$ = main.picright
END SELECT
drawgrids
drawscreen
drawman
drawmini
stats

END SUB

SUB updateClock

fmin = VAL(MID$(switchTime$, 4, 2))
cmin = VAL(MID$(curTime$, 4, 2))
fsec = VAL(MID$(switchTime$, 7, 2))
csec = VAL(MID$(curTime$, 7, 2))

ft = fmin * 60 + fsec
ct = cmin * 60 + csec

p = (ct) - (ft)
ratio! = p / dayCycleSecs

colX = tmex + ratio * 36 + 1

IF prevX < colX AND prevX <> 0 THEN colX = colX - 1

FOR x = 1 TO ratio * 36
  IF day = 1 THEN
    newCol = 31 - INT((15 / 36) * x)
  ELSE
    newCol = 16 + INT((15 / 36) * x)
  END IF
  LINE (tmex + x, tmey)-(tmex + x, tmey + 4), newCol, BF
NEXT


dt = INT(ratio * 12)
IF dt = 0 THEN dt = 1
IF day = 1 THEN
  IF dt < 6 THEN
    a$ = "AM"
    dt = dt + 6
  ELSEIF dt = 6 THEN
    a$ = "PM"
    dt = 12
  ELSE
    a$ = "PM"
    dt = dt - 6
  END IF
ELSE
  IF dt < 6 THEN
    a$ = "PM"
    dt = dt + 6
  ELSEIF dt = 6 THEN
    a$ = "AM"
    dt = 12
  ELSE
    a$ = "AM"
    dt = dt - 6
  END IF
END IF

dayTime$ = STR$(dt)

IF day = 1 THEN
  dayTime$ = dayTime$ + a$
ELSE
  dayTime$ = dayTime$ + a$
END IF

LOCATE clky - 1, clkx
PRINT "TIME:"
LOCATE clky, clkx
PRINT dayTime$ + SPACE$(2)

END SUB

