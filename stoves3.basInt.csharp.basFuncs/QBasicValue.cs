using System;
using System.Globalization;

namespace stoves3.basInt.csharp.basFuncs
{
    public enum QBasicDataType
    {
        Single,   // ! or default
        Double,   // #
        Integer,  // %
        Long,     // &
        String    // $
    }

    /// <summary>
    /// Represents a dynamically typed QBasic runtime value (number or string)
    /// with faithful QBasic numeric/string conversion and formatting semantics.
    /// </summary>
    public readonly struct QBasicValue
    {
        public QBasicDataType DataType { get; }
        public double NumberValue { get; }
        public string StringValue { get; }

        public bool IsString => DataType == QBasicDataType.String;
        public bool IsNumeric => !IsString;

        private QBasicValue(QBasicDataType type, double num, string str)
        {
            DataType = type;
            NumberValue = num;
            StringValue = str;
        }

        public static QBasicValue FromNumber(double value, QBasicDataType type = QBasicDataType.Double)
        {
            if (type == QBasicDataType.String)
                return FromString(new QBasicValue(QBasicDataType.Double, value, null).FormatForInspector());
            if (type == QBasicDataType.Integer) value = Math.Round(value);
            else if (type == QBasicDataType.Long) value = Math.Round(value);
            return new QBasicValue(type, value, null);
        }

        public static QBasicValue FromInt(int value) => new QBasicValue(QBasicDataType.Integer, value, null);
        public static QBasicValue FromString(string value) => new QBasicValue(QBasicDataType.String, 0, value ?? string.Empty);

        public static QBasicValue DefaultForVariableName(string name)
        {
            var type = InferTypeFromName(name);
            return type == QBasicDataType.String ? FromString(string.Empty) : FromNumber(0, type);
        }

        public static QBasicDataType InferTypeFromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return QBasicDataType.Single;
            return name[^1] switch
            {
                '$' => QBasicDataType.String,
                '%' => QBasicDataType.Integer,
                '&' => QBasicDataType.Long,
                '#' => QBasicDataType.Double,
                '!' => QBasicDataType.Single,
                _ => QBasicDataType.Single
            };
        }

        public static string TypeDisplayName(QBasicDataType type) => type switch
        {
            QBasicDataType.String => "STRING ($)",
            QBasicDataType.Integer => "INTEGER (%)",
            QBasicDataType.Long => "LONG (&)",
            QBasicDataType.Single => "SINGLE (!)",
            QBasicDataType.Double => "DOUBLE (#)",
            _ => "SINGLE"
        };

        public int EstimatedByteSize() => DataType switch
        {
            QBasicDataType.Integer => 2,
            QBasicDataType.Long => 4,
            QBasicDataType.Single => 4,
            QBasicDataType.Double => 8,
            QBasicDataType.String => 4 + (StringValue?.Length ?? 0), // 4-byte descriptor + chars
            _ => 4
        };

        public double AsDouble() => IsNumeric ? NumberValue : QBasicLibrary.Val(StringValue);
        public int AsInt() => (int)Math.Round(AsDouble());
        public long AsLong() => (long)Math.Round(AsDouble());
        public bool IsTruthy() => IsNumeric ? Math.Abs(NumberValue) > 1e-12 : !string.IsNullOrEmpty(StringValue);

        public string AsString() => IsString ? (StringValue ?? string.Empty) : FormatForPrint();

        /// <summary>
        /// QBasic PRINT numeric formatting: positive/zero numbers have a leading space AND trailing space;
        /// negative numbers have a leading minus and trailing space.
        /// </summary>
        public string FormatForPrint()
        {
            if (IsString) return StringValue ?? string.Empty;

            string raw;
            if (Math.Abs(NumberValue - Math.Truncate(NumberValue)) < 1e-10 && Math.Abs(NumberValue) < 1e15)
            {
                raw = ((long)Math.Truncate(NumberValue)).ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                raw = NumberValue.ToString("G7", CultureInfo.InvariantCulture);
            }

            return NumberValue >= 0 ? $" {raw} " : $"{raw} ";
        }

        public string FormatForInspector()
        {
            if (IsString) return $"\"{StringValue ?? string.Empty}\"";
            if (Math.Abs(NumberValue - Math.Truncate(NumberValue)) < 1e-10 && Math.Abs(NumberValue) < 1e15)
                return ((long)Math.Truncate(NumberValue)).ToString(CultureInfo.InvariantCulture);
            return NumberValue.ToString("G7", CultureInfo.InvariantCulture);
        }

        public QBasicValue CoerceTo(QBasicDataType targetType)
        {
            if (targetType == QBasicDataType.String)
                return IsString ? this : FromString(AsString());
            return FromNumber(AsDouble(), targetType);
        }
    }
}
