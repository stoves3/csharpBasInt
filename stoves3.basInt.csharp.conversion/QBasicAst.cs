using System;
using System.Collections.Generic;
using System.Linq;
using stoves3.basInt.csharp.basFuncs;

namespace stoves3.basInt.csharp.conversion
{
    public class UserTypeField
    {
        public string Name { get; init; }
        public string TypeName { get; init; } // INTEGER, LONG, SINGLE, DOUBLE, STRING, or UDT
        public int FixedStringLength { get; init; }
    }

    public class UserTypeDefinition
    {
        public string Name { get; init; }
        public List<UserTypeField> Fields { get; } = new List<UserTypeField>();
        public int StartLine { get; init; }
        public int EndLine { get; set; }
    }

    public class QBasicProgram
    {
        public string Name { get; set; } = "PROGRAM.BAS";
        public string SourceText { get; set; } = string.Empty;
        public string[] SourceLines { get; set; } = Array.Empty<string>();
        public List<BasStatement> MainStatements { get; } = new List<BasStatement>();
        public Dictionary<string, BasProcedure> Procedures { get; } = new Dictionary<string, BasProcedure>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, UserTypeDefinition> UserTypes { get; } = new Dictionary<string, UserTypeDefinition>(StringComparer.OrdinalIgnoreCase);
        public List<string> DeclaredProcedures { get; } = new List<string>();
        public List<object> DataItems { get; } = new List<object>();
        public Dictionary<string, int> DataLabelOffsets { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<int>> LabelLines { get; } = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<int>> LabelReferences { get; } = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);

        public void RecordLabelLine(string labelName, int line)
        {
            if (string.IsNullOrEmpty(labelName) || line <= 0) return;
            if (!LabelLines.TryGetValue(labelName, out var list))
            {
                list = new List<int>();
                LabelLines[labelName] = list;
            }
            if (!list.Contains(line)) list.Add(line);
        }

        public void BuildLabelReferenceIndex()
        {
            LabelReferences.Clear();

            void RecordRef(string lbl, int lineNo)
            {
                if (string.IsNullOrWhiteSpace(lbl) || lineNo <= 0 || lbl == "0" || lbl == "__RESUME_NEXT__") return;
                if (!LabelReferences.TryGetValue(lbl, out var list))
                {
                    list = new List<int>();
                    LabelReferences[lbl] = list;
                }
                list.Add(lineNo);
            }

            void Walk(IEnumerable<BasStatement> stmts)
            {
                if (stmts == null) return;
                foreach (var st in stmts)
                {
                    switch (st)
                    {
                        case GotoStmt g: RecordRef(g.TargetLabel, g.SourceLine); break;
                        case GosubStmt gs: RecordRef(gs.TargetLabel, gs.SourceLine); break;
                        case ReturnStmt rt: RecordRef(rt.TargetLabel, rt.SourceLine); break;
                        case RestoreStmt rs: RecordRef(rs.TargetLabel, rs.SourceLine); break;
                        case OnErrorStmt oe: RecordRef(oe.TargetLabel, oe.SourceLine); break;
                        case ResumeStmt rm: RecordRef(rm.TargetLabel, rm.SourceLine); break;
                        case IfStmt iff:
                            foreach (var b in iff.Branches) Walk(b.Statements);
                            break;
                        case SelectCaseStmt sc:
                            foreach (var c in sc.Cases) Walk(c.Statements);
                            break;
                        case ForStmt f: Walk(f.Body); break;
                        case WhileStmt w: Walk(w.Body); break;
                        case DoLoopStmt d: Walk(d.Body); break;
                    }
                }
            }

            Walk(MainStatements);
            foreach (var proc in Procedures.Values) Walk(proc.Body);
        }

        /// <summary>
        /// Returns all source line numbers referencing <paramref name="labelName"/>. When the same label name
        /// exists in multiple scopes (e.g. inside two SUBs), filters to the scope containing <paramref name="defLine"/>.
        /// </summary>
        public List<int> GetLabelReferences(string labelName, int defLine)
        {
            if (string.IsNullOrEmpty(labelName) || !LabelReferences.TryGetValue(labelName, out var all) || all.Count == 0)
                return new List<int>();

            if (!LabelLines.TryGetValue(labelName, out var defs) || defs.Count <= 1 || defLine <= 0)
                return all.OrderBy(l => l).ToList();

            BasProcedure ContainingProc(int lineNo)
            {
                foreach (var p in Procedures.Values)
                {
                    if (lineNo >= p.StartLine && lineNo <= p.EndLine) return p;
                }
                return null;
            }

            var targetProc = ContainingProc(defLine);
            return all.Where(l => ReferenceEquals(ContainingProc(l), targetProc)).OrderBy(l => l).ToList();
        }

        public int FindLabelLine(string labelName, int fromLine, out string scopeDescription)
        {
            scopeDescription = null;
            if (string.IsNullOrEmpty(labelName) || !LabelLines.TryGetValue(labelName, out var lines) || lines.Count == 0)
                return 0;

            BasProcedure ContainingProc(int lineNo)
            {
                foreach (var p in Procedures.Values)
                {
                    if (lineNo >= p.StartLine && lineNo <= p.EndLine) return p;
                }
                return null;
            }

            int bestLine = lines[0];
            if (lines.Count > 1 && fromLine > 0)
            {
                var fromProc = ContainingProc(fromLine);
                foreach (int candidate in lines)
                {
                    var candProc = ContainingProc(candidate);
                    if (ReferenceEquals(candProc, fromProc))
                    {
                        bestLine = candidate;
                        break;
                    }
                }
            }

            var proc = ContainingProc(bestLine);
            scopeDescription = proc != null
                ? $"in {(proc.IsFunction ? "FUNCTION" : "SUB")} {proc.Name}"
                : "in main program";
            return bestLine;
        }
        public Dictionary<char, QBasicDataType> DefaultLetterTypes { get; } = new Dictionary<char, QBasicDataType>();
        public int OptionBase { get; set; } = 0;
        public List<string> IncludedFiles { get; } = new List<string>();
        /// <summary>Main module, resolved include files and linked sibling modules, in source order (line ranges refer to <see cref="SourceLines"/>).</summary>
        public List<ProgramModuleInfo> Modules { get; } = new List<ProgramModuleInfo>();
        /// <summary>QuickBASIC metacommands found in the source ('$INCLUDE, '$DYNAMIC, '$STATIC) with their line numbers.</summary>
        public List<MetaCommandInfo> MetaCommands { get; } = new List<MetaCommandInfo>();
        /// <summary>True when the program (at its end) is in '$DYNAMIC array mode.</summary>
        public bool DynamicArraysDefault { get; set; }
        /// <summary>Returns the module index containing the 1-based source line (0 = main).</summary>
        public int ModuleIndexForLine(int line)
        {
            for (int i = 0; i < Modules.Count; i++)
                if (line >= Modules[i].StartLine && line <= Modules[i].EndLine) return i;
            return 0;
        }
        /// <summary>First DATA item index of each module (QuickBASIC keeps one DATA pointer per module); -1 when the module has no DATA.</summary>
        public Dictionary<int, int> ModuleDataStart { get; } = new Dictionary<int, int>();
        public List<string> ParseWarnings { get; } = new List<string>();

        public QBasicDataType ResolveDefaultType(string varName)
        {
            if (string.IsNullOrEmpty(varName)) return QBasicDataType.Single;
            char last = varName[^1];
            if (last == '$' || last == '%' || last == '&' || last == '#' || last == '!')
                return QBasicValue.InferTypeFromName(varName);
            char first = char.ToUpperInvariant(varName[0]);
            if (DefaultLetterTypes.TryGetValue(first, out var defType))
                return defType;
            return QBasicDataType.Single;
        }
    }

    public class ProgramModuleInfo
    {
        public string Name { get; init; }
        /// <summary>"main", "include" or "module".</summary>
        public string Kind { get; init; }
        public int StartLine { get; init; }
        public int EndLine { get; init; }
    }

    public class MetaCommandInfo
    {
        public int Line { get; init; }
        /// <summary>INCLUDE, DYNAMIC or STATIC.</summary>
        public string Directive { get; init; }
        public string Argument { get; init; }
        public bool Resolved { get; set; }
    }

    /// <summary>BYVAL argument marker used in CALL ABSOLUTE(BYVAL x, ...).</summary>
    public class ByValExpr : BasExpr
    {
        public BasExpr Inner { get; init; }
    }

    public class BasProcedure
    {
        public string Name { get; init; }
        public bool IsFunction { get; init; }
        public bool IsStatic { get; set; }
        public List<string> Parameters { get; } = new List<string>();
        public Dictionary<string, string> ParameterTypes { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<BasStatement> Body { get; } = new List<BasStatement>();
        public int StartLine { get; init; }
        public int EndLine { get; set; }
    }

    /// <summary>
    /// Represents a writable variable target: scalar (X), array element (map(x, y)),
    /// UDT field (queen.x), or array-of-UDT field (bees(i).x).
    /// </summary>
    public class AssignTarget
    {
        public string VariableName { get; init; }
        public List<BasExpr> ArrayIndices { get; init; } // null for scalar
        public string MemberField { get; init; }         // non-null for bees(i).x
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
        public bool IsStatic { get; init; }
        public List<DimDeclaration> Declarations { get; } = new List<DimDeclaration>();
    }

    public class DimDeclaration
    {
        public string Name { get; init; }
        public List<BasExpr> LowerBounds { get; } = new List<BasExpr>();
        public List<BasExpr> Dimensions { get; } = new List<BasExpr>();
        public string ExplicitType { get; init; }
        public int FixedStringLength { get; init; }
    }

    public class EraseStmt : BasStatement
    {
        public List<string> ArrayNames { get; } = new List<string>();
    }

    public class ConstStmt : BasStatement
    {
        public string Name { get; init; }
        public BasExpr Value { get; init; }
        public List<(string Name, BasExpr Value)> Definitions { get; } = new List<(string Name, BasExpr Value)>();
    }

    public class AssignStmt : BasStatement
    {
        public string VariableName { get; init; }
        public List<BasExpr> ArrayIndices { get; init; } // null for scalar
        public string MemberField { get; init; }         // non-null for bees(i).x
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
        public List<AssignTarget> Targets { get; } = new List<AssignTarget>();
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
        public AssignTarget Left { get; init; }
        public AssignTarget Right { get; init; }
        public string VarA { get; init; }
        public string VarB { get; init; }
    }

    public class ReadStmt : BasStatement
    {
        public List<string> TargetVariables { get; } = new List<string>();
        public List<AssignTarget> Targets { get; } = new List<AssignTarget>();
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

    public class MkDirStmt : BasStatement
    {
        public BasExpr Path { get; init; }
    }

    public class FilesListStmt : BasStatement
    {
        public BasExpr Pattern { get; init; }
    }

    public class GraphicsStmt : BasStatement
    {
        public string Command { get; init; } // PSET, PRESET, LINE, CIRCLE, PAINT
        public bool Step1 { get; init; }
        public bool Step2 { get; init; }
        public BasExpr X1 { get; init; }
        public BasExpr Y1 { get; init; }
        public BasExpr X2 { get; init; }
        public BasExpr Y2 { get; init; }
        public BasExpr Radius { get; init; }
        public BasExpr StartAngleExpr { get; init; }
        public BasExpr EndAngleExpr { get; init; }
        public BasExpr AspectExpr { get; init; }
        public BasExpr ColorExpr { get; init; }
        public BasExpr BorderColorExpr { get; init; }
        public string BoxFlag { get; init; } // null, "B", "BF"
    }

    public class GetGraphicsStmt : BasStatement
    {
        public bool Step1 { get; init; }
        public bool Step2 { get; init; }
        public BasExpr X1 { get; init; }
        public BasExpr Y1 { get; init; }
        public BasExpr X2 { get; init; }
        public BasExpr Y2 { get; init; }
        public string ArrayName { get; init; }
        public BasExpr IndexExpr { get; init; }
    }

    public class PutGraphicsStmt : BasStatement
    {
        public bool Step1 { get; init; }
        public BasExpr X { get; init; }
        public BasExpr Y { get; init; }
        public string ArrayName { get; init; }
        public BasExpr IndexExpr { get; init; }
        public string Action { get; init; } // XOR, PSET, PRESET, AND, OR
    }

    public class MidAssignStmt : BasStatement
    {
        public AssignTarget Target { get; init; }
        public BasExpr StartExpr { get; init; }
        public BasExpr LengthExpr { get; init; }
        public BasExpr ValueExpr { get; init; }
    }

    public class GetFileStmt : BasStatement
    {
        public BasExpr FileHandle { get; init; }
        public BasExpr RecordPosition { get; init; }
        public AssignTarget Target { get; init; }
    }

    public class PutFileStmt : BasStatement
    {
        public BasExpr FileHandle { get; init; }
        public BasExpr RecordPosition { get; init; }
        public AssignTarget Target { get; init; }
    }

    public class SeekStmt : BasStatement
    {
        public BasExpr FileHandle { get; init; }
        public BasExpr PositionExpr { get; init; }
    }

    public class ViewGraphicsStmt : BasStatement
    {
        public bool IsReset { get; init; }
        public bool IsScreenCoords { get; init; }
        public BasExpr X1 { get; init; }
        public BasExpr Y1 { get; init; }
        public BasExpr X2 { get; init; }
        public BasExpr Y2 { get; init; }
        public BasExpr FillColor { get; init; }
        public BasExpr BorderColor { get; init; }
    }

    public class DefSegStmt : BasStatement
    {
        public BasExpr SegmentExpr { get; init; } // null => reset to default DGROUP
    }

    public class BsaveStmt : BasStatement
    {
        public BasExpr FileName { get; init; }
        public BasExpr OffsetExpr { get; init; }
        public BasExpr LengthExpr { get; init; }
    }

    public class BloadStmt : BasStatement
    {
        public BasExpr FileName { get; init; }
        public BasExpr OffsetExpr { get; init; }
    }

    public class PokeStmt : BasStatement
    {
        public BasExpr AddressExpr { get; init; }
        public BasExpr ValueExpr { get; init; }
    }

    public class OutStmt : BasStatement
    {
        public BasExpr PortExpr { get; init; }
        public BasExpr ValueExpr { get; init; }
    }

    public class PaletteStmt : BasStatement
    {
        public BasExpr AttributeExpr { get; init; }
        public BasExpr ColorExpr { get; init; }
    }

    public class RunProgramStmt : BasStatement
    {
        public BasExpr TargetProgram { get; init; }
        public bool IsChain { get; init; }
    }

    public class ShellStmt : BasStatement
    {
        public BasExpr CommandExpr { get; init; }
    }

    public class PcopyStmt : BasStatement
    {
        public BasExpr SourcePage { get; init; }
        public BasExpr DestPage { get; init; }
    }

    public class DataStmt : BasStatement
    {
        public int StartOffset { get; init; }
        public List<object> Items { get; } = new List<object>();
    }

    public class OnErrorStmt : BasStatement
    {
        public string TargetLabel { get; init; } // "0" disables error handler
    }

    public class ResumeStmt : BasStatement
    {
        public bool IsNext { get; init; }
        public string TargetLabel { get; init; }
    }

    public class WaitStmt : BasStatement
    {
        public BasExpr PortExpr { get; init; }
        public BasExpr AndMaskExpr { get; init; }
        public BasExpr XorMaskExpr { get; init; }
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

    public class MemberAccessExpr : BasExpr
    {
        public BasExpr Target { get; init; }
        public string FieldName { get; init; }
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
