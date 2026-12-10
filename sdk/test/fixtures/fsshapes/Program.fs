// Shapes (lib/Shapes.cs) from F#: shapes written by hand for a record, a
// union and an F# list, printed and hashed by lib's visitors. SPIKE: no
// generator sees F# types, so these are what a tool would have to write.
open System
open TypeShapes

type Point = { X: int; Y: int }

type Figure =
    | Circle of radius: int
    | Rect of width: int * height: int
    | Empty

type Drawing = { Name: string; Origin: Point; Figures: Figure list }

[<Struct>]
type PointShape(value: Point) =
    interface IShape with
        member _.Accept<'V when 'V :> IShapeVisitor>(visitor: byref<'V>) =
            visitor.BeginObject "Point"
            visitor.Member("X", Shapes.Int32Shape value.X)
            visitor.Member("Y", Shapes.Int32Shape value.Y)
            visitor.EndObject()

[<Struct>]
type FigureShape(value: Figure) =
    interface IShape with
        member _.Accept<'V when 'V :> IShapeVisitor>(visitor: byref<'V>) =
            match value with
            | Circle r ->
                visitor.BeginObject "Circle"
                visitor.Member("radius", Shapes.Int32Shape r)
            | Rect (w, h) ->
                visitor.BeginObject "Rect"
                visitor.Member("width", Shapes.Int32Shape w)
                visitor.Member("height", Shapes.Int32Shape h)
            | Empty -> visitor.BeginObject "Empty"
            visitor.EndObject()

[<Struct>]
type FigureListShape(value: Figure list) =
    interface IShape with
        member _.Accept<'V when 'V :> IShapeVisitor>(visitor: byref<'V>) =
            visitor.BeginSequence(List.length value)
            let mutable rest = value
            while not rest.IsEmpty do
                visitor.Item(FigureShape rest.Head)
                rest <- rest.Tail
            visitor.EndSequence()

[<Struct>]
type DrawingShape(value: Drawing) =
    interface IShape with
        member _.Accept<'V when 'V :> IShapeVisitor>(visitor: byref<'V>) =
            visitor.BeginObject "Drawing"
            visitor.Member("Name", Shapes.StringShape value.Name)
            visitor.Member("Origin", PointShape value.Origin)
            visitor.Member("Figures", FigureListShape value.Figures)
            visitor.EndObject()

[<EntryPoint>]
let main _ =
    let d = { Name = "logo"; Origin = { X = 1; Y = 2 }; Figures = [ Circle 3; Rect(4, 5); Empty ] }
    Shape.Line(DrawingShape d)
    Shape.Line(FigureShape(Rect(6, 7)))
    let same = Shape.Hash(DrawingShape { d with Name = "lo" + "go" })
    let other = Shape.Hash(DrawingShape { d with Figures = [ Circle 3 ] })
    let h = Shape.Hash(DrawingShape d)
    Out.Line(if h = same && h <> other then "hash ok" else "hash wrong")
    0
