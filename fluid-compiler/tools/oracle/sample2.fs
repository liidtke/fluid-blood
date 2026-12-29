namespace OracleSample

module Use =
    let origin = { Point.X = 0; Point.Y = 0 }
    let shape = Shape.Circle 2.0
    let color = Color.Green
    let counter = Counter(3)
    let described = Functions.describe shape
    let area = Functions.area shape
    let fact5 = Functions.fact 5
    let boxed = { Box.Value = 7 }
