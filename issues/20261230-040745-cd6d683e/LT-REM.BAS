  ' - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -
  ' LANTURN By Neil C. Obremski (Mar 2011)
  '
   DEFINT A-Z: KEY OFF: RANDOMIZE TIMER: OPTION BASE 1: SCREEN 7, 1, 1, 0: WIDTH 40: WINDOW: VIEW: CLS
   DEF FNSS4(W,H) = 4 + FIX(FIX((W * 4 + 7) / 8) * H / 2)
   DEF FNCOLLIDE(X1,W1,O1,X2,W2,O2) = ABS(X1+(F1*W1)-X2+(F2*W2))
   DIM WX(5), WY(5), WS(5), WP(5) ' Wolves
   DIM BX(10), BY(10), BH!(10), BV!(10) ' Blood
    ' Initialize Keyboard (ESC=QUIT, ARROW KEYS=MOVE)
      KEY 15, CHR$(0)+CHR$(&H01): KEY(15) ON: ON KEY(15) GOSUB 9990
      KEY 16, CHR$(0)+CHR$(&H39): KEY(16) ON: ON KEY(16) GOSUB 160
      KEY(11) ON: KEY(12) ON: KEY(13) ON: KEY(14) ON: ON KEY(11) GOSUB 180: ON KEY(12) GOSUB 181: ON KEY(13) GOSUB 182: ON KEY(14) GOSUB 183
    GOTO 200
160   BA = BA + 1: RETURN ' 16/39 = SPACE (BUTTON "A")
180   MY = MY - 1: RETURN ' 11 = ARROW UP
181   MX = MX - 1: RETURN ' 12 = ARROW LEFT
182   MX = MX + 1: RETURN ' 13 = ARROW RIGHT
183   MY = MY + 1: RETURN ' 14 = ARROW DOWN
    ' Keybuffer SUB (i.e. QB arrow key check) -- MEMORY LEAKS w/ STRING CONCAT
      K$ = INKEY$: IF K$ = "" THEN RETURN
      IF K$ = CHR$(0) + CHR$(72) THEN MY = MY - 1
      IF K$ = CHR$(0) + CHR$(75) THEN MX = MX - 1
      IF K$ = CHR$(0) + CHR$(77) THEN MX = MX + 1
      IF K$ = CHR$(0) + CHR$(80) THEN MY = MY + 1
      ' IF K$ = " " THEN BA = BA + 1
      WHILE INKEY$ <> "": WEND ' clear buffer
      RETURN
200 ' Initialize Palettes
    ' Initialize Sprites (P=Player, L=Light, A=Arm, W=Wolf, M=Moon)
      DIM CTBL(256): GOSUB 7000
      DIM SP1(FNSS4(32,64)), SA1(FNSS4(64,32)), SL1(FNSS4(96,64)), SM1(FNSS4(32,32)), ST1(FNSS4(32,100))
      CLS: LINE (0,0) - (31,61), 15, B: LOCATE 2,2: PRINT "P";: LOCATE 3,2: PRINT "L";: LOCATE 4,2: PRINT "A";: LOCATE 5,2: PRINT "Y";: LOCATE 6,2: PRINT "E";: LOCATE 7,2: PRINT "R";: GET (0,0) - (31, 61), SP1
      CLS: W = 64: H = 32: GOSUB 8000: PUT (0,0), SW1 ' Wolf Sprites
      CLS: LINE (0,0) - (63,31), 4, B: LOCATE 2,2: PRINT "LANTERN": GET (0,0) - (63,31), SA1
      CLS: CIRCLE (48,32), 32, 14: PAINT (48,32), 14, 14: GET (0,0) - (95,63), SL1
      CLS: LINE (0,0) - (31,31), 8, BF: CIRCLE(16,16), 16, 15: PAINT (16,16), 15: GET (0,0) - (31,31), SM1
      CLS: LINE (10,0) - (10,100), 0: GET (0,0) - (31, 99), ST1
      CLS: LINE (0,0) - (319,100), 8, BF: PCOPY 1,2
    ' Reset Game Variables
      PX = 128: PY = 118: PT! = 0: PV = 0: PL = 100: PF = 1: PR = 0: PH = 100' Player (L=Lantern)
      MX = 0: MY = 0: BA = 0 ' Movement Trackers
      L = 0: PC! = 0 ' Level / Percent Complete
      D = 0 ' Distance Calculator
      BC = 0: BI = 0 ' Blood Count / Index
      I = 0: J = 0: X = 0: Y = 0: W = 0: H = 0: A$ = "": C$ = "" ' Registers
      FOR I = 1 TO 5: WX(I) = 0: WY(I) = (I - 1) * 32: WS(I) = 15: WP(I) = 1: NEXT I
    ' Title Screen
      CLS
      LOCATE 1,1: PRINT "LANTURN "; FRE(0); " -> "; FRE("")
      PCOPY 1,0
      MX = 0: MY = 0: BA = 0: WHILE INKEY$ <> "": A$ = INKEY$: WEND
900   ' Wait for ANY key (including arrows)
      WHILE TIMER < T2: WEND: T1! = TIMER + .0334: T2! = T1! + .0334: A$ = INKEY$
      IF A$ = "" AND MX = 0 AND MY = 0 AND BA = 0 THEN 900
      CLS : MX = 0: MY = 0: BA = 0
2000 ' -- MAIN LOOP --
       L = L + 1: PC! = L / 1000: PCOPY 1,0: PCOPY 2,1: T1! = TIMER + .0334: T2! = TIMER + .0334
       ' PLAYER / LANTERN
       IF MX <> 0 THEN PF = SGN(SGN(MX) + 1): I = MX: PX = PX + I: MX = MX - I: IF PX < 32 THEN PX = 32 ELSE IF PX > 256 THEN PX = 256
       IF MY <> 0 THEN I = MY: PY = PY + I: MY = MY - I: IF PY < 100 THEN PY = 100 ELSE IF PY > 136 THEN PY = 136
       'GOSUB 190 ' For QB
       I = BA: IF I > 0 THEN BA = BA - I: PL = PL - 1: PR = 1: PUT (PX - 32 + (32 * PF), PY), SA1 ELSE PR = 0
       PUT (PX, PY), SP1
       IF PR = 1 THEN PUT (PX - 32, PY), SL1, XOR
       ' MOON / SUN
       IF L < 1000 THEN PUT (PC! * 288, ABS(SIN(1.57 + (PC! * 3.14))) * 20), SM1, OR
       ' WOLVES
       FOR I = 1 TO PC! * 5
         D = ABS(PX-(WX(I)+(SGN(SGN(WS(I))+1)*32)))
         ON WP(I) GOTO 3100, 3200, 3300, 3400, 3500, 3600, 3700
2390   NEXT I
       ' BLOOD
       FOR BI = 1 TO 10
         IF BX(BI) > 0 THEN 4100
2490   NEXT BI
       ' TREES
       PUT (0,0), ST1, AND
       ' ...
       ' ...
       ' STATUS
       LOCATE 25, 1: COLOR 15: PRINT "FUEL: "; PL; " HEALTH: "; PH;
       ' Timer Wait
       WHILE TIMER < T1!
         ' extra time for effects
       WEND
       WHILE TIMER < T2!: WEND
     GOTO 2000
     ' WOLF STATE CHANGERS (set WP(I), reset WT(I), and GOTO 2290)
3010  WP(I) = 1: GOTO 2390
      WP(I) = 2: GOTO 2390
3030  WP(I) = 3: WS(I) = WS(I) * - 1: GOTO 2390
3040  WP(I) = 4: WS(I) = SGN(WS(I)) * D / 5: GOTO 2390
3100 ' WOLF SUB: INACTIVE ... SPAWN?
      IF RND < 0.5 THEN 2390 ' nope
      WX(I) = SGN(CINT(RND)) * 256: WY(I) = 100 + FIX(RND * 68): WS(I) = 5 + (RND * 15)
      IF WX(I) > 0 THEN WS(I) = WS(I) * -1 ' go left instead of right
      WP(I) = 2 ' set purpose to seeking
      PUT (WX(I), WY(I)), SW1, OR
     ON (SGN(SGN(WS(I))+1)*6) + (L MOD 6) + 1 GOTO 8501, 8502, 8503, 8504, 8505, 8506, 8507, 8508, 8509, 8510, 8511, 8512
3200 ' WOLF SUB: SEEKING
      WX(I) = WX(I) + WS(I): IF WX(I) < 0 OR WX(I) > 256 THEN 3010
      WY(I) = WY(I) + SGN(PY - WY(I)): IF WY(I) > 168 THEN WY(I) = 168
      IF D < 64 AND PR = 1 THEN 3030 ' Run Away!
      IF D < 32 AND PR = 0 THEN 3040 ' Attack!
     ON (SGN(SGN(WS(I))+1)*6) + (L MOD 6) + 1 GOTO 8501, 8502, 8503, 8504, 8505, 8506, 8507, 8508, 8509, 8510, 8511, 8512
3300 ' WOLF SUB: RUNNING AWAY
      WX(I) = WX(I) + WS(I): IF WX(I) < 0 OR WX(I) > 256 THEN 3010
      WY(I) = WY(I) + SGN(WY(I) - PY): IF WY(I) > 168 THEN WY(I) = 168
     ON (SGN(SGN(WS(I))+1)*6) + (L MOD 6) + 1 GOTO 8501, 8502, 8503, 8504, 8505, 8506, 8507, 8508, 8509, 8510, 8511, 8512
3400 ' WOLF SUB: ATTACKING
      IF PR = 1 THEN 3030
      IF PH > 0 THEN PH = PH - 1
      GOSUB 4000
     ON (SGN(SGN(WS(I))+1)*6) + (L MOD 6) + 1 GOTO 8501, 8502, 8503, 8504, 8505, 8506, 8507, 8508, 8509, 8510, 8511, 8512
4000 ' BLOOD SUB: SPAWN
      IF BC = 10 THEN RETURN
      BC = BC + 1: BI = 0
      FOR J = 1 TO 10
       IF BX(J) = 0 THEN BI = J: J = 10
      NEXT J
      PSET (100 + BI, 99), 0
      IF BI = 0 THEN SCREEN 0: STOP ' Baaad
      BX(BI) = PX + FIX(16 * RND) + 8: BY(BI) = PY + FIX(16 * RND) + 8
      BH!(BI) = (9.99 * RND) - 5.01: BV!(BI) = -9.99 * RND
     RETURN
4100 ' BLOOD SUB: FALL
      PSET (BX(BI), BY(BI)), 4
      BX(BI) = BX(BI) + BH!(BI)
      BY(BI) = BY(BI) + BV!(BI)
      BH!(BI) = BH!(BI) + (-1 * SGN(BH!(BI))): BV!(BI) = BV!(BI) + 1.01
      IF BY(BI) > PY + 48 THEN BX(BI) = 0: BC = BC - 1
     GOTO 2490
7000 ' SPRITE SUBS (INIT HERE)
     CTBL(ASC(" ")) = 0
     CTBL(ASC("#")) = 1
     CTBL(ASC("R")) = 4
     CTBL(ASC(".")) = 7
     CTBL(ASC("+")) = 8
     RETURN
7100 ' SPRITE SUB: DRAW STANDARD
      CLS
      FOR Y = 1 TO H
       READ A$
       FOR X = 1 TO W
        PSET (X-1,Y-1), CTBL(ASC(MID$(A$,X,1)))
      NEXT X, Y
     RETURN
7200 ' SPRITE SUB: DRAW MIRRORED
      CLS
      FOR Y = 1 TO H
       READ A$
       FOR X = 1 TO W
        PSET (W-X,Y-1), CTBL(ASC(MID$(A$,X,1)))
      NEXT X, Y
     RETURN
8000 DATA "                                                                "
     DATA "                                                                "
     DATA "                                                                "
     DATA "                                                                "
     DATA "                                                                "
     DATA "          #.##.+#                                               "
     DATA "         ###++.#.####                                           "
     DATA "        #.+++..+++...####        ######                         "
     DATA "       #+..+++++++.++..++##    ##++++++###  ######              "
     DATA "       #.RRRR+...++.+++.##.####++++++++++.##..++++##         #  "
     DATA "     ##.RRRR++..+..+++++#...++++++++++++++.#...+++++###     ##  "
     DATA "   ##..++++++...+..+++++...+++++++++++++++...##..+++++.#####+#  "
     DATA "  ##+..++++.+++..+.++++##.+++...++.++++++....####..+++++++++.## "
     DATA "  #+.++..##..++++.++++.#.+++..++++...++++....+#  #...++++++...# "
     DATA "   #..##..#........+++++.++...++++...+++++....+#  #..........#  "
     DATA "    ##..###..........+.++++....+++....++++.#...+#  #........#   "
     DATA "      ###.....#........++++++...+...#.++++..##.#    ##....##    "
     DATA "        ####.#..+++##..++.+++++.....#.++.....###      ####      "
     DATA "            ###..###..++.+.+.+++#.####.+#.....###               "
     DATA "            #.###.#....+...++#..#######..#.######               "
     DATA "            #..#...#..#....++.#########...###...#               "
     DATA "             #.##...#..#.#.....##########.#####..#              "
     DATA "            #++.#.#.######.++..#   #######.###...#              "
     DATA "           #++..#.#####  #.+..#    ###### #  ##..#              "
     DATA "           #+..####     #.+..#      #####     #..#              "
     DATA "           #..###       #++.#         ####    #..#              "
     DATA "            #...#       #+.#          ##.#     #..#             "
     DATA "             ###        #...#        ##..#     #+.#             "
     DATA "                         #..#       #...#     #++.#             "
     DATA "                          ##        ####     #+.+.#             "
     DATA "                                             #####              "
     DATA "                                                                "
     DIM SW1(FNSS4(64,32)), SW7(FNSS4(64,32)): RESTORE 8000
     GOSUB 7100: GET (0,0)-(63,31), SW1: RESTORE 8000: GOSUB 7200: GET (0,0)-(63,31),SW7
8050 DATA "                                                                "
     DATA "              ## ###                                            "
     DATA "             ####.+#                                            "
     DATA "           ##..+++####                                          "
     DATA "         ##+++++..+++.####                                      "
     DATA "        #+..+++++++++++..+###                                   "
     DATA "       #+.RRRR+.+++.++.....+.##                                 "
     DATA "       #.RRRR+....+++++....+++.##    ######                     "
     DATA "    ###..++++++..+..++++.++++++++####++++++###  ########        "
     DATA "   ##...+++++...++.++..++++++...++++++++..++.###++++++++##      "
     DATA "   #.+++++....+++++.+++..++++....++++++++++++.....++++++++###   "
     DATA "    #...#.##...++..+.++++++++..++++++++++++++..##...+++++++++## "
     DATA "     ##..###........+..+++++...+++++++++++++...####....+++++... "
     DATA "       ###.............++++++.+.++++++++++++..+.#  #..........# "
     DATA "          ####.....##..+..++++..++++...++++....+#   ##.......## "
     DATA "             ##...##...+++.+.+.#.......+++....#.+#    #######   "
     DATA "             ##.#.#.#..++.+++.##....#..++++....###              "
     DATA "              ###.#.##......++####..##..++......#               "
     DATA "            ###.##...##..#.....#######.#+........#              "
     DATA "           #+....##.###.###....#########......#.###             "
     DATA "           #+..## ########.....#  #######...#..####             "
     DATA "          #+.##   ## #  #++...#   #########.#####.#             "
     DATA "          #+.#         #++..##     ####### #.# #...#            "
     DATA "         ##..#        #...##        ######  #   #..#            "
     DATA "         #..#         #...#           #####      #.#            "
     DATA "         ###           #...#           ##.#      #..#           "
     DATA "                        ###             #.#      #+.#           "
     DATA "                                       #..#      #..#           "
     DATA "                                      #..#      #++.#           "
     DATA "                                      ####      #++.#           "
     DATA "                                                ####            "
     DATA "                                                                "
     DIM SW2(FNSS4(64,32)), SW8(FNSS4(64,32)): RESTORE 8050
     GOSUB 7100: GET (0,0)-(63,31), SW2: RESTORE 8050: GOSUB 7200: GET (0,0)-(63,31),SW8
8100 DATA "                                                                "
     DATA "                    ###                                         "
     DATA "        ##    ######.+######                                    "
     DATA "       #+#  ##.+#...+..++++.###    #####                        "
     DATA "      #.#####++#...+++.+++++++.####.+++.##                      "
     DATA "      ##..+++.....++.++....++++++++++..++.###########           "
     DATA "     #.+++++++++++..++++.+..++++++++++++++.#.++++++++###        "
     DATA "     #++++++...+......+++...+++++++++++++++.......+++++.##      "
     DATA "    #.++.RR++...++++....++...++++++++++++++..###....+++++.#     "
     DATA "    #.+.RRR++..++.++++.++++++++++++++++++....#####....++++.#    "
     DATA "    #.+RRR++++++++++...++++.+++++++++++++++...+#  ##.....++##   "
     DATA "  ##.+++++++..++..+++.++++++..+++++.+++++......+#   #.....+.#   "
     DATA " ##..+++++++++++++....+..+++.#.++....+++++.......#   ##....+.#  "
     DATA " #..++++.##...+++.....++.+++.#........+++++.....#      ###.+##  "
     DATA "  #++.##.#....+........++...+###..##...+++.+....##        #.#   "
     DATA "   ####...........##.#.+++...########....++......##        ##   "
     DATA "       ##..##...##.###...+..#   ######.....#..#..#          #   "
     DATA "        ####.#.######......#     #######.#..###..##             "
     DATA "       ############........#      #########.####...#            "
     DATA "     ###...###   #+++...###        ####### ## #....#            "
     DATA "    #....###    #++..###            ##..#      ##.+.#           "
     DATA "   #+...##     #++.##                 ##.##      #++.#          "
     DATA "  #++..#       #++.#                   #..#       #++#          "
     DATA " #++.##        #...#                    #+#       #++#          "
     DATA "#++.#           #..#                     ##        #+#          "
     DATA "####             ##                                 ##          "
     DATA "                                                                "
     DATA "                                                                "
     DATA "                                                                "
     DATA "                                                                "
     DATA "                                                                "
     DATA "                                                                "
     DIM SW3(FNSS4(64,32)), SW9(FNSS4(64,32)): RESTORE 8100
     GOSUB 7100: GET (0,0)-(63,31), SW3: RESTORE 8100: GOSUB 7200: GET (0,0)-(63,31),SW9
8150 DATA "                                                                "
     DATA "                                              ##++++++##        "
     DATA "                               ######      ###+++++++++.#       "
     DATA "                   ## ###   ###.++++.######.++++++....+++##     "
     DATA "       ##    ## # #+##++####.++++..++..#.++++++.........++#     "
     DATA "      #.#   #.####++.++..++++++++++.++...............#####.#    "
     DATA "      #.####++#.#++..++++++++++++++++++.###############   ##    "
     DATA "      ##+++++.++..+..++++++++++++++++++..#                 #    "
     DATA "     #.++++++++++...+++.++++++++++++++...##                     "
     DATA "     #++++++..++.+++++...+++++++.+++++....#                     "
     DATA "    #.++.RR++.++++++.+++..+++++..++++++...##                    "
     DATA "    #++.RRR++..++++.+++++.+++++..+++++++...#                    "
     DATA "    #++RRR+++++++++..++..++.++...++++++...#                     "
     DATA "  ##.+++++++..++...+.+++.+........++++.....#                    "
     DATA " ##..+++++++++++....#+.+++.....##.++.++.#.#                     "
     DATA " #..+++++##.+++++....++++..######..+...+.###                    "
     DATA "  #++.##.#...+++...#.++.+..#######........##                    "
     DATA "   ####...........##......#########......####                   "
     DATA "     #####......#.#+...###     ######.#.#...##                  "
     DATA "         ###.#.###.++..###      ########......##                "
     DATA "         #..######++..##         ###########....#               "
     DATA "         #...#  #++..#               ##..#  ##.+#               "
     DATA "         #..#   #+..#                  #+#   #++#               "
     DATA "        #...#  #++.#                    ##    #.#               "
     DATA "        #..#   #++#                            ##               "
     DATA "        #..#  #+++#                                             "
     DATA "       #..#   #+..#                                             "
     DATA "      #.+.#   #..#                                              "
     DATA "     ##+.#    ###                                               "
     DATA "    #+++.#                                                      "
     DATA "    #####                                                       "
     DATA "                                                                "
     DIM SW4(FNSS4(64,32)), SW10(FNSS4(64,32)): RESTORE 8150
     GOSUB 7100: GET (0,0)-(63,31), SW4: RESTORE 8150: GOSUB 7200: GET (0,0)-(63,31),SW10
8200 DATA "                                                       #####+#  "
     DATA "                             ########          ########+++++.#  "
     DATA "                           ##.++++++.##     ###.+++++++++++.#   "
     DATA "              ##    ## ####.+++++...++.#####.++++++++++++..#    "
     DATA "         ##  #+#  ##+##+#.+++++++++.+++...+++++++++++.....###   "
     DATA "        #.###++###++#.++.+++++++++++++..................###     "
     DATA "        ##++++#.+++.++++++++++++++++++...#####.......###        "
     DATA "       #+++++.++++.+++++++++++++++++++.....#  #######           "
     DATA "      #++..++..++...+++.+++++++++++++++...#                     "
     DATA "      #+.RRR.+...++.++...++++++..++++++..#                      "
     DATA "      #+RRR+++++++++++..++++++...+++++++..##                    "
     DATA "    ##++RR++++..++++++++++......#.++++.+....#                   "
     DATA "  ##.+++++++++...++..+++.++##...#.+++......##                   "
     DATA "  #..+++++.++++++++..+++..+.######.+......##                    "
     DATA "   #......##++...++++++++.++.######........#                    "
     DATA "    #####.#......++++.++.++..########......#                    "
     DATA "       #...........++++++.+##  ########.....#                   "
     DATA "        ####.........++++..+#   ##### ###...#                   "
     DATA "            ###........++...#    ###     #..#                   "
     DATA "             ##....#......##    ####     #..#                   "
     DATA "              ####.###....#     ###     #..#                    "
     DATA "                ##..##..##     #..#     #+.#                    "
     DATA "                  ####...##    ###     #++.#                    "
     DATA "                    ##+..#.#           #++#                     "
     DATA "                     #+.#..#           ###                      "
     DATA "                    #++.##.#                                    "
     DATA "                    #+.#  ##                                    "
     DATA "                  ##++.#                                        "
     DATA "                 #+++.#                                         "
     DATA "                #+++.#                                          "
     DATA "                #####                                           "
     DATA "                                                                "
     DIM SW5(FNSS4(64,32)), SW11(FNSS4(64,32)): RESTORE 8200
     GOSUB 7100: GET (0,0)-(63,31), SW5: RESTORE 8200: GOSUB 7200: GET (0,0)-(63,31),SW11
8250 DATA "                                                                "
     DATA "                                                                "
     DATA "          ##  ####                                              "
     DATA "         #.###+++######  ###                                    "
     DATA "         ##++++#.+++.#.##++###   ######                         "
     DATA "        #++++...+++.#...+++...###.+++++##    #######            "
     DATA "       #++++++++++++++++++.+++++++++++++.####+++++++####      # "
     DATA "       #+.RRR+++++++++++++++.++++++++++++...++++++++++++####### "
     DATA "      ##.RRR++++..++++++++++++++++++++++++.......+++++++++++++# "
     DATA "    ###.+++++++..++..++.++++++++++++++++++..####....+++++++..#  "
     DATA "   ##..+++++++++++++...++..+++++++++++++....#   ##............# "
     DATA "   #+.++++....+++...++++..++++++++++++++....#     #.........##  "
     DATA "    #......#..+++....+++++++++++.++++++++...#      ##.....##    "
     DATA "     ##...##....++....+++++++++..+++++++.+..#        #####      "
     DATA "       ###.........+++++++++......++++++..++.#                  "
     DATA "          ###.......++..++.+++..#..+++.+....##                  "
     DATA "             ##......++.+++.++..##...+.....##                   "
     DATA "              ###....++++++.++.#####........#                   "
     DATA "               #####..+.+++++++#####......#..#                  "
     DATA "               ######....+++++++######.....##                   "
     DATA "                ######.....++++###..####...#                    "
     DATA "                #########...+.+#..####.....#                    "
     DATA "                 ####### ##....#####..+..##                     "
     DATA "                 ######    ##...###++..##                       "
     DATA "                  ####       #..###..##                         "
     DATA "                             #..#####                           "
     DATA "                              #+.#                              "
     DATA "                              #++#                              "
     DATA "                             #.++#                              "
     DATA "                            #++.#                               "
     DATA "                            #####                               "
     DATA "                                                                "
     DIM SW6(FNSS4(64,32)), SW12(FNSS4(64,32)): RESTORE 8250
     GOSUB 7100: GET (0,0)-(63,31), SW6: RESTORE 8250: GOSUB 7200: GET (0,0)-(63,31),SW12
     RETURN
     ' PUT helpers
8501 PUT (WX(I), WY(I)), SW1, OR: GOTO 2390
8502 PUT (WX(I), WY(I)), SW2, OR: GOTO 2390
8503 PUT (WX(I), WY(I)), SW3, OR: GOTO 2390
8504 PUT (WX(I), WY(I)), SW4, OR: GOTO 2390
8505 PUT (WX(I), WY(I)), SW5, OR: GOTO 2390
8506 PUT (WX(I), WY(I)), SW6, OR: GOTO 2390
8507 PUT (WX(I), WY(I)), SW7, OR: GOTO 2390
8508 PUT (WX(I), WY(I)), SW8, OR: GOTO 2390
8509 PUT (WX(I), WY(I)), SW9, OR: GOTO 2390
8510 PUT (WX(I), WY(I)), SW10, OR: GOTO 2390
8511 PUT (WX(I), WY(I)), SW11, OR: GOTO 2390
8512 PUT (WX(I), WY(I)), SW12, OR: GOTO 2390
     RETURN
9990 CLS : SCREEN 0, 0, 0, 0: WIDTH 80: CLS : END

