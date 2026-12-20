using System;
using System.Collections.Generic;

namespace stoves3.basInt.csharp.conversion
{
    public class QBasicProgram
    {
        public string Name { get; set; } = "PROGRAM.BAS";
        public string SourceText { get; set; } = string.Empty;
        public string[] SourceLines { get; set; } = Array.Empty<string>();
        public List<BasStatement> MainStatements { get; } = new List<BasStatement>();
        public Dictionary<string, BasProcedure> Procedures { get; } = new Dictionary<string, BasProcedure>(StringComparer.OrdinalIgnoreCase);
        public List<string> DeclaredProcedures { get; } = new List<string>();
        public List<object> DataItems { get; } = new List<object>();
        public List<string> ParseWarnings { get; } = new List<string>();
    }

    public class BasProcedure
    {
        public string Name { get; init; }
        public bool IsFunction { get; init; }
        public List<string> Parameters { get; } = new List<string>();
        public List<BasStatement> Body { get; } = new List<BasStatement>();
        public int StartLine { get; init; }
        public int EndLine { get; set; }
    }

    #region Statements

    public abstract class BasStatement
    {
        public int SourceLine { get; init; }
        public string SourcePreview { get; init; } = string.Empty;
    }

    public class LabelStmt : BasStatement
    {
        public string LabelName { get; init; }
    }

    public class SharedStmt : BasStatement
    {
        public List<string> VariableNames { get; } = new List<string>();
    }

    public class DimStmt : BasStatement
    {
        public bool IsShared { get; init; }
        public bool IsRedim { get; init; }
        public List<DimDeclaration> Declarations { get; } = new List<DimDeclaration>();
    }

    public class DimDeclaration
    {
        public string Name { get; init; }
        public List<BasExpr> Dimensions { get; } = new List<BasExpr>();
        public string ExplicitType { get; init; }
    }

    public class ConstStmt : BasStatement
    {
        public string Name { get; init; }
        public BasExpr Value { get; init; }
    }

    public class AssignStmt : BasStatement
    {
        public string VariableName { get; init; }
        public List<BasExpr> ArrayIndices { get; init; } // null for scalar
        public BasExpr Value { get; init; }
    }

    public class PrintItem
    {
        public BasExpr Expression { get; init; } // null for bare separator
        public string Separator { get; init; }   // ",", ";", or null (newline at end)
        public bool IsTabCall { get; init; }
        public bool IsSpcCall { get; init; }
    }

    public class PrintStmt : BasStatement
    {
        public BasExpr FileHandle { get; init; } // null for screen
        public List<PrintItem> Items { get; } = new List<PrintItem>();
        public bool SuppressNewLine { get; set; }
    }

    public class ClsStmt : BasStatement
    {
        public BasExpr Mode { get; init; }
    }

    public class ScreenStmt : BasStatement
    {
        public BasExpr Mode { get; init; }
        public BasExpr ColorSwitch { get; init; }
        public BasExpr ActivePage { get; init; }
        public BasExpr VisualPage { get; init; }
    }

    public class ColorStmt : BasStatement
    {
        public BasExpr Foreground { get; init; }
        public BasExpr Background { get; init; }
        public BasExpr Border { get; init; }
    }

    public class LocateStmt : BasStatement
    {
        public BasExpr Row { get; init; }
        public BasExpr Column { get; init; }
        public BasExpr Cursor { get; init; }
    }

    public class WidthStmt : BasStatement
    {
        public BasExpr Columns { get; init; }
        public BasExpr Rows { get; init; }
    }

    public class ViewPrintStmt : BasStatement
    {
        public BasExpr TopRow { get; init; }
        public BasExpr BottomRow { get; init; }
    }

    public class InputStmt : BasStatement
    {
        public BasExpr FileHandle { get; init; } // null for keyboard
        public bool IsLineInput { get; init; }
        public string Prompt { get; init; }
        public bool ShowQuestionMark { get; init; } = true;
        public List<string> TargetVariables { get; } = new List<string>();
    }

    public class SleepStmt : BasStatement
    {
        public BasExpr Seconds { get; init; } // null => wait for keypress
    }

    public class PlayStmt : BasStatement
    {
        public BasExpr MusicString { get; init; }
    }

    public class SoundStmt : BasStatement
    {
        public BasExpr Frequency { get; init; }
        public BasExpr DurationTicks { get; init; }
    }

    public class BeepStmt : BasStatement { }

    public class GotoStmt : BasStatement
    {
        public string TargetLabel { get; init; }
    }

    public class GosubStmt : BasStatement
    {
        public string TargetLabel { get; init; }
    }

    public class ReturnStmt : BasStatement
    {
        public string TargetLabel { get; init; }
    }

    public class CallStmt : BasStatement
    {
        public string ProcedureName { get; init; }
        public List<BasExpr> Arguments { get; } = new List<BasExpr>();
    }

    public class IfBranch
    {
        public BasExpr Condition { get; init; } // null for ELSE
        public List<BasStatement> Statements { get; } = new List<BasStatement>();
        public int SourceLine { get; init; }
    }

    public class IfStmt : BasStatement
    {
        public List<IfBranch> Branches { get; } = new List<IfBranch>();
    }

    public class CaseClause
    {
        public bool IsElse { get; init; }
        public List<CaseMatch> Matches { get; } = new List<CaseMatch>();
        public List<BasStatement> Statements { get; } = new List<BasStatement>();
        public int SourceLine { get; init; }
    }

    public class CaseMatch
    {
        public string ComparisonOp { get; init; } // null for equality/range, or "=", "<>", "<", "<=", ">", ">="
        public BasExpr Value { get; init; }
        public BasExpr RangeEnd { get; init; }    // non-null for "a TO b"
    }

    public class SelectCaseStmt : BasStatement
    {
        public BasExpr TestExpression { get; init; }
        public List<CaseClause> Cases { get; } = new List<CaseClause>();
    }

    public class ForStmt : BasStatement
    {
        public string LoopVar { get; init; }
        public BasExpr StartExpr { get; init; }
        public BasExpr EndExpr { get; init; }
        public BasExpr StepExpr { get; init; }
        public List<BasStatement> Body { get; } = new List<BasStatement>();
    }

    public class WhileStmt : BasStatement
    {
        public BasExpr Condition { get; init; }
        public List<BasStatement> Body { get; } = new List<BasStatement>();
    }

    public class DoLoopStmt : BasStatement
    {
        public BasExpr PreCondition { get; init; }
        public bool PreIsUntil { get; init; }
        public BasExpr PostCondition { get; init; }
        public bool PostIsUntil { get; init; }
        public List<BasStatement> Body { get; } = new List<BasStatement>();
    }

    public class ExitStmt : BasStatement
    {
        public string TargetKind { get; init; } // FOR, DO, SUB, FUNCTION
    }

    public class EndProgramStmt : BasStatement { }

    public class RandomizeStmt : BasStatement
    {
        public BasExpr Seed { get; init; }
    }

    public class SwapStmt : BasStatement
    {
        public string VarA { get; init; }
        public string VarB { get; init; }
    }

    public class ReadStmt : BasStatement
    {
        public List<string> TargetVariables { get; } = new List<string>();
    }

    public class RestoreStmt : BasStatement
    {
        public string TargetLabel { get; init; }
    }

    public class OpenStmt : BasStatement
    {
        public BasExpr FileName { get; init; }
        public string Mode { get; init; } // INPUT, OUTPUT, APPEND, BINARY, RANDOM
        public BasExpr Handle { get; init; }
    }

    public class CloseStmt : BasStatement
    {
        public List<BasExpr> Handles { get; } = new List<BasExpr>();
    }

    public class WriteFileStmt : BasStatement
    {
        public BasExpr FileHandle { get; init; }
        public List<BasExpr> Values { get; } = new List<BasExpr>();
    }

    public class KillStmt : BasStatement
    {
        public BasExpr FileName { get; init; }
    }

    public class ChDirStmt : BasStatement
    {
        public BasExpr Path { get; init; }
    }

    public class FilesListStmt : BasStatement
    {
        public BasExpr Pattern { get; init; }
    }

    public class GraphicsStmt : BasStatement
    {
        public string Command { get; init; } // PSET, PRESET, LINE, CIRCLE
        public BasExpr X1 { get; init; }
        public BasExpr Y1 { get; init; }
        public BasExpr X2 { get; init; }
        public BasExpr Y2 { get; init; }
        public BasExpr Radius { get; init; }
        public BasExpr ColorExpr { get; init; }
        public string BoxFlag { get; init; } // null, "B", "BF"
    }

    public class NoOpStmt : BasStatement
    {
        public string Note { get; init; }
    }

    #endregion

    #region Expressions

    public abstract class BasExpr { }

    public class NumberLiteralExpr : BasExpr
    {
        public double Value { get; init; }
        public string RawText { get; init; }
    }

    public class StringLiteralExpr : BasExpr
    {
        public string Value { get; init; }
    }

    public class VariableExpr : BasExpr
    {
        public string Name { get; init; }
    }

    public class CallOrArrayExpr : BasExpr
    {
        public string Name { get; init; }
        public List<BasExpr> Arguments { get; } = new List<BasExpr>();
    }

    public class UnaryExpr : BasExpr
    {
        public string Operator { get; init; } // "-", "+", "NOT"
        public BasExpr Operand { get; init; }
    }

    public class BinaryExpr : BasExpr
    {
        public string Operator { get; init; } // "+", "-", "*", "/", "\\", "MOD", "^", "=", "<>", "<", "<=", ">", ">=", "AND", "OR", "XOR"
        public BasExpr Left { get; init; }
        public BasExpr Right { get; init; }
    }

    #endregion
}
