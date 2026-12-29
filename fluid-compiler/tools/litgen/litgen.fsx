// Deterministic .NET oracle for util/literals tests.
// Usage: dotnet fsi tools/litgen/litgen.fsx > /tmp/litgen.txt
// Emits exact System.Double/Single/Decimal/BigInteger vectors for embedding in
// util/literals_tests.blood.

open System
open System.Globalization
open System.Numerics

let qstr (s: string) =
    let sb = Text.StringBuilder()
    sb.Append('"') |> ignore
    for ch in s do
        match ch with
        | '"' -> sb.Append("\\\"") |> ignore
        | '\\' -> sb.Append("\\\\") |> ignore
        | '\n' -> sb.Append("\\n") |> ignore
        | '\r' -> sb.Append("\\r") |> ignore
        | '\t' -> sb.Append("\\t") |> ignore
        | c -> sb.Append(c) |> ignore
    sb.Append('"') |> ignore
    sb.ToString()

let fmtBits64 (x: double) = sprintf "0x%016X" (BitConverter.DoubleToUInt64Bits x)
let fmtBits32 (x: single) = sprintf "0x%08X" (uint32 (BitConverter.SingleToInt32Bits x))

let floatInputs : string list = [
    "0"; "-0"; "+0"; "0.0"; "-0.0"; "0.0000"; "-0.0000e-5"
    "1"; "1.0"; "-1.0"; "+1.5"; " 1.5 "; "\t-1.5\n"
    "1."; ".5"; "+.123"; "1.e2"; "1e2"; "1E+2"; "1e-2"; "123.456e-7"; "1.234e+10"
    "0.1"; "0.2"; "0.3"; "0.30000000000000004"; "3.141592653589793"; "2.718281828459045"
    "9007199254740992"; "9007199254740993"; "9007199254740994"; "9007199254740995"
    "4503599627370496"; "4503599627370497"; "1.7976931348623157e308"; "1.7976931348623158e308"; "1.7976931348623159e308"
    "-1.7976931348623157e308"; "1e308"; "1e309"; "-1e309"; "1e400"; "1e-308"; "1e-320"; "1e-323"; "1e-324"; "1e-400"
    "4.9406564584124654e-324"; "2.4703282292062327e-324"; "2.4703282292062328e-324"; "5e-324"; "2.5e-324"; "3e-324"
    "2.2250738585072011e-308"; "2.2250738585072012e-308"; "2.2250738585072013e-308"; "2.2250738585072014e-308"
    "7.038531e-26"; "7.038531e-26"; "1.40129846e-45"; "1.4e-45"; "7.006492321624086e-46"; "1e-45"; "1e-46"
    "3.4028234663852886e38"; "3.4028235e38"; "3.4028235677973362e38"; "3.4028235677973366e38"; "3.4028236e38"
    "1.1754943508222875e-38"; "1.1754944e-38"; "1.1754942e-38"
    "1234567890123456789012345678901234567890.1234567890123456789"
    "0.000000000000000000000000000000000000000000001234567890123456789012345"
    "1.000000000000000000000000000000000000000000000000000000000000000000000000000001"
    "1.0000000000000000000000000000000000000000000000000000000000000000000000000000001"
    "3.14159265358979323846264338327950288419716939937510582097494459230781640628620899"
    "99999999999999999999999999999999999999999999999999999999999999999999999999999999"
    "10000000000000000000000000000000000000000000000000000000000000000000000000000000"
    "179769313486231570814527423731704356798070567525844996598917476803157260780028538760589558632766878171540458953514382464234321326889464182768467546703537516986049910576551282076245490090389328944075868508455133942304583236903222948165808559332123348274797826204144723168738177180919299881250404026184124858368"
    "179769313486231580793728971405303415079934132710037826936173778980444968292764750946649017977587207096330286416692887910946555547851940402630657488671505820681908902000708383676273854845817711531764475730270069855571366959622842914819860834936475292719074168444365510704342711559699508093042880177904174497791"
    "0.50000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000001"
    "NaN"; "-NaN"; "+NaN"; "nan"; "  -nAn  "; "Infinity"; "+Infinity"; "-Infinity"; "+infinity"; "-inFiNiTy"
]

let floatInvalid : string list = [
    ""; "."; "+"; "-"; "+."; "-."; "1e"; "1e+"; "1e-"; "1..2"; "1.2.3"
    "inf"; "+inf"; "-inf"; "INF"; "infinityx"; "nanx"; " 1 . 5"; "1 0"; "1,000"
    "0x10"; "0x1p2"; "1.0d"; "1.0f"; "1.0m"; " "; "--1"; "++1"; "1e2.3"
]

let printFloatVectors () =
    printfn "// f64 vectors: (input, bits)"
    for s in floatInputs do
        let clean = s.Replace("_", "")
        let r =
            try
                let v = Double.Parse(clean, NumberStyles.Float, CultureInfo.InvariantCulture)
                fmtBits64 v
            with e -> "ERR " + e.GetType().Name
        printfn "        (%s, %s)," (qstr s) r
    printfn "// f32 vectors: (input, bits)"
    for s in floatInputs do
        let clean = s.Replace("_", "")
        let r =
            try
                let v = Single.Parse(clean, NumberStyles.Float, CultureInfo.InvariantCulture)
                fmtBits32 v
            with e -> "ERR " + e.GetType().Name
        printfn "        (%s, %s)," (qstr s) r
    printfn "// invalid float inputs"
    printfn "let bad = [%s]" (String.Join("; ", floatInvalid |> List.map (qstr)))

let decimalInputs : string list = [
    "0"; "-0"; "+0"; "0.0"; "0.00"; "-0.00"; "0.0000000000000000000000000000"
    "1"; "+1"; "-1"; "1.0"; "1.00"; "1.20"; "001.20"; "1.20e0"; "120e-2"
    "120e-1"; "1200e-2"; "1200e-3"; "1e2"; "100e-2"; "1.2e1"; "1.20e1"; "1.20e-1"
    "123.4500e-2"; "1234500e-4"; "1.2300"; "1.2300e-1"
    "1e-27"; "1e-28"; "1e-29"; "1e-30"; "10e-29"; "1.00e-28"; "0.00e-29"
    "-0."; "-0e0"; "-0e-29"; "-0e-30"; "0e999999999"; "0e-999999999"
    "79228162514264337593543950335"; "79228162514264337593543950335.0"
    "79228162514264337593543950335.4"; "79228162514264337593543950335.5"
    "79228162514264337593543950334.5"; "79228162514264337593543950336"
    "1e28"; "1e29"; "1e100000000"; "1e-100000000"; "1e2147483647"; "1e-2147483648"
    "1e99999999999999999999"; "1e-99999999999999999999"
    "1234567890123456789012345678"; "12345678901234567890123456789"
    "123456789012345678901234567890"; "1.2345678901234567890123456789"
    "1.23456789012345678901234567895"; "1.23456789012345678901234567885"
    "1.23456789012345678901234567894"; "9.9999999999999999999999999999"
    "0.00000000000000000000000000001"; "0.00000000000000000000000000005"
    "0.00000000000000000000000000015"; "0.00000000000000000000000000025"
    "3.0500000000000000000001e-27"; "3.05000000000000000000001e-27"
    "1.5e-28"; "2.5e-28"; "3.5e-28"; "1.23456789012345678901234567885e0"
    " 1.5 "; "\t-1.5\n"; "1+"; "1-"; "1,234.5"; "1,23.5"; "1,2.3"; "1,2e1"
    "1,"; "1,,2"; "1,2,3"; "1234567.89"; "1e000000000000000000000000000001"
    "1e-000000000000000000000000000001"; "12345678901234567890123456789012345"
    ; "123456789012345678901234567890e-10"
]

let decimalInvalid : string list = [
    ""; "."; "+"; "-"; "+."; "-."; "NaN"; "inf"; "1e"; "1e+"; "1e-"
    "1.2.3"; ",1"; "1 ,2"; "1, 2"; "+-1"; "- 1"; "1e2.3"; "1e 2"; "1 e2"
    "1/2"; "0x10"; "1e2e3"; "--1"
]

let printDecimalVectors () =
    printfn "// decimal vectors: (input, status, lo, mid, hi, flags)"
    for s in decimalInputs do
        try
            let d = Decimal.Parse(s, NumberStyles.AllowExponent ||| NumberStyles.Number, CultureInfo.InvariantCulture)
            let b = Decimal.GetBits d
            printfn "        (%s, .Ok, 0x%08Xu32, 0x%08Xu32, 0x%08Xu32, 0x%08Xu32)," (qstr s) (uint32 b[0]) (uint32 b[1]) (uint32 b[2]) (uint32 b[3])
        with e ->
            let st = if e :? OverflowException then ".Overflow" else ".Malformed"
            printfn "        (%s, %s, 0u32, 0u32, 0u32, 0u32)," (qstr s) st
    printfn "let decimal_invalid = [%s]" (String.Join("; ", decimalInvalid |> List.map (qstr)))

let bigIntInputs : string list = [
    "0"; "-0"; "+0"; "000"; "-000"; "1"; "+1"; "-1"; "00123"; "-00123"
    "2147483647"; "2147483648"; "-2147483648"; "-2147483649"
    "9223372036854775807"; "9223372036854775808"; "-9223372036854775808"; "-9223372036854775809"
    "18446744073709551615"; "18446744073709551616"; "-18446744073709551616"
    "1234567890123456789012345678901234567890"
    "-1234567890123456789012345678901234567890"
    "79228162514264337593543950336"
    "1" + String('0', 100) + "1"
    "9" + String('9', 199)
]

let bigOps : (string * string) list = [
    ("0", "0")
    ("1", "-1")
    ("-123456789", "987654321")
    ("123456789012345678901234567890", "987654321098765432109876543210")
    ("-123456789012345678901234567890", "987654321098765432109876543210")
    ("123456789012345678901234567890", "-987654321098765432109876543210")
    ("-123456789012345678901234567890", "-987654321098765432109876543210")
    ("170141183460469231731687303715884105727", "170141183460469231731687303715884105727")
    ("-170141183460469231731687303715884105728", "340282366920938463463374607431768211455")
    ("1" + String('0', 80), "1" + String('0', 80) + "1")
    (String('9', 120), String('8', 80))
]

let bigRadixSamples : (string * int) list = [
    ("0", 2); ("101010", 2); ("1111111111111111111111111111111111111111111111111111111111111111", 2)
    ("777", 8); ("1777777777777777777777", 8); ("377777777777777777777777", 8)
    ("ff", 16); ("DEADBEEF", 16); ("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF", 16)
    ("z", 36); ("ZZ", 36); ("1000000000000000000000000000000000000000", 36)
    ("-ff", 16); ("+101", 2); ("-777", 8)
]

let printBigIntVectors () =
    printfn "// bigint parse vectors: (decimal text, value)"
    for s in bigIntInputs do
        let v = BigInteger.Parse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture)
        printfn "        (%s, %s)," (qstr s) (qstr (v.ToString(CultureInfo.InvariantCulture)))
    printfn "// bigint op vectors: (a, b, a+b, a-b, a*b)"
    for (a, b) in bigOps do
        let x = BigInteger.Parse(a, CultureInfo.InvariantCulture)
        let y = BigInteger.Parse(b, CultureInfo.InvariantCulture)
        printfn "        (%s, %s, %s, %s, %s)," (qstr a) (qstr b) (qstr ((x + y).ToString())) (qstr ((x - y).ToString())) (qstr ((x * y).ToString()))
    printfn "// bigint radix vectors: (digits, radix, decimal)"
    for (s, r) in bigRadixSamples do
        let sign, digits =
            if s.StartsWith("-") then "-", s.Substring(1)
            elif s.StartsWith("+") then "", s.Substring(1)
            else "", s
        // Parse manually for arbitrary radix 2..36
        let mutable v = BigInteger.Zero
        for ch in digits do
            let d =
                if ch >= '0' && ch <= '9' then int ch - int '0'
                elif ch >= 'a' && ch <= 'z' then int ch - int 'a' + 10
                else int ch - int 'A' + 10
            v <- v * BigInteger(r) + BigInteger(d)
        if sign = "-" then v <- -v
        printfn "        (%s, %du32, %s)," (qstr s) r (qstr (v.ToString()))

let printIntegerReferences () =
    let samples = [
        ("int32", "0xFFFFFFFF", try int32 "0xFFFFFFFF" |> string with _ -> "ERR")
        ("int32", "0x80000000", try int32 "0x80000000" |> string with _ -> "ERR")
        ("int32", "0x100000000", try int32 "0x100000000" |> string with _ -> "ERR")
        ("int32", "-0x80000000", try int32 "-0x80000000" |> string with _ -> "ERR")
        ("int64", "0xFFFFFFFFFFFFFFFF", try int64 "0xFFFFFFFFFFFFFFFF" |> string with _ -> "ERR")
        ("int64", "0x8000000000000000", try int64 "0x8000000000000000" |> string with _ -> "ERR")
        ("uint64", "0xFFFFFFFFFFFFFFFF", try uint64 "0xFFFFFFFFFFFFFFFF" |> string with _ -> "ERR")
        ("uint32", "0xFFFFFFFF", try uint32 "0xFFFFFFFF" |> string with _ -> "ERR")
    ]
    printfn "// conversion references"
    for (ty, s, v) in samples do
        printfn "// %s %s => %s" ty (qstr s) v

let run () =
    printIntegerReferences ()
    printFloatVectors ()
    printDecimalVectors ()
    printBigIntVectors ()

run ()
