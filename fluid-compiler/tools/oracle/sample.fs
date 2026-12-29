namespace OracleSample

open System

/// A user attribute used to check attribute shape dumps.
[<AttributeUsage(AttributeTargets.All, AllowMultiple = true)>]
type MarkAttribute(name: string) =
    inherit Attribute()
    member _.Name = name

[<Mark("point")>]
type Point =
    { X: int
      Y: int }

[<Mark("box")>]
type Box<'T when 'T : comparison> =
    { Value: 'T }

[<RequireQualifiedAccess>]
type Shape =
    | [<Mark("circle")>] Circle of radius: float
    | [<Mark("rect")>] Rect of width: float * height: float
    | Empty

type Color =
    | Red = 0
    | Green = 1
    | Blue = 2

type SampleError(message: string) =
    inherit Exception(message)

exception SampleException of code: int * detail: string

[<Sealed>]
type Counter(start: int) =
    let mutable count = start
    member _.Value = count
    member _.Increment(by: int) =
        count <- count + by
        count
    member this.Add(x: int) : int = this.Value + x
    static member Zero = Counter(0)

module Functions =
    let inline addOne x = x + 1

    let area shape =
        match shape with
        | Shape.Circle r -> Math.PI * r * r
        | Shape.Rect(w, h) -> w * h
        | Shape.Empty -> 0.0

    let describe (s: Shape) = sprintf "%A" s

    let rec fact n = if n <= 1 then 1 else n * fact (n - 1)

    let optionValue = Some 42
    let tuple = (1, "two", true)
    let listTest = [ 1; 2; 3 ]
