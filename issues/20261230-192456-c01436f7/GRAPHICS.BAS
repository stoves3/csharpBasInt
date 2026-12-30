DECLARE SUB ascreen (BYVAL mode%)
DECLARE SUB apset (BYVAL x%, BYVAL y%, BYVAL c%)
DEFINT A-Z
DIM starttime AS DOUBLE, asmtime AS DOUBLE, bastime AS DOUBLE
SCREEN 13

starttime = TIMER
FOR c = 0 TO 1
  FOR y = 0 TO 199
    FOR x = 0 TO 319
      PSET (x, y), c
    NEXT x
  NEXT y
NEXT c
bastime = TIMER - starttime

PRINT "That was method #1"
r$ = INPUT$(1)

starttime = TIMER
FOR c = 0 TO 1
  FOR y = 0 TO 199
    DEF SEG = (&HA000 + 20 * y)
    FOR x = 0 TO 319
      POKE (x), c
    NEXT x
  NEXT y
NEXT c
asmtime = TIMER - starttime

PRINT "That was method #2"
PRINT "Guess which one was assembler"
r$ = INPUT$(1)

PRINT "(#1) BAS Time :"; bastime
PRINT "(#2) ASM Time :"; asmtime
r$ = INPUT$(1)

SCREEN 0

