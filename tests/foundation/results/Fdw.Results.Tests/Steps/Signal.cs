namespace Fdw.Results.Tests.Steps;

/// <summary>
/// A union this project declares while it references Fdw.Results (FDW-8210). It is compiled for net11.0, where the compiler's union types are
/// the runtime's. If Fdw.Results' own were there too, it would not compile (CS0433, CS1685).
/// </summary>
internal union Signal(Red, Green);
