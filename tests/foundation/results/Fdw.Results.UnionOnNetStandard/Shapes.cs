using System.Runtime.CompilerServices;

namespace Fdw.Results.UnionOnNetStandard;

/// <summary>Uses a union and a result inside the netstandard2.0 assembly (FDW-8210), so that running it loads the types it was compiled against.</summary>
public static class Shapes
{
    /// <summary>Says which case a shape is, in a switch with no default arm.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The case.</returns>
    public static string Describe(Shape shape) => shape switch
    {
        Circle => "circle",
        Square => "square",
    };

    /// <summary>Says whether the shape is the union interface this assembly was compiled against.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>True when it is.</returns>
    public static bool IsUnion(Shape shape) => (object)shape is IUnion;

    /// <summary>Gives the shape as a result.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The success that carries it.</returns>
    public static Result<Shape> Found(Shape shape) => Result<Shape>.Succeeded(shape);
}
