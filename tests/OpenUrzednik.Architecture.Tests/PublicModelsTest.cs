using System.Reflection;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0029: public models are `sealed record`s, so a minor version adds data as an `init` property without changing a constructor or
// `Deconstruct`, and equality compares values (#446: a retention context written as a plain class). A model is a public class or struct
// of the flat-file package that holds only get-only or init properties and a constructor: no methods of its own, no property an app
// sets after creation (that is an options class) and no base class (that is an error type).
public class PublicModelsTest
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    [Fact]
    public void PublicModel_Always_IsASealedRecord()
    {
        // Arrange
        var types = PublicSurface.Types().Where(type => type.Assembly == typeof(MF.WhiteList.FlatFile.WhiteListFlatFileTelemetry).Assembly).ToList();

        // Act
        var offenders = Offenders(types);

        // Assert
        types.Count(IsModel).ShouldBeGreaterThan(0, "no model found in the flat-file package: the detection broke");
        offenders.ShouldBeEmpty("ADR-0029: a public model (only properties and a constructor) is a `sealed record`: declare it `public sealed record Name`, "
            + "with an explicit constructor and get-only properties (see WhiteListFlatFileRefreshResult), and its own Equals and GetHashCode when it holds a list");
    }

    [Fact]
    public void Offenders_Always_FlagAPlainModelAndAnUnsealedRecordOnly()
    {
        // Act
        var offenders = Offenders(
        [
            typeof(PlainModel), typeof(SealedRecordModel), typeof(OpenRecordModel), typeof(ClassWithAMethod), typeof(OptionsLikeClass),
            typeof(DerivedClass), typeof(WithoutProperties), typeof(PlainModelWithAHelper),
        ]);

        // Assert
        offenders.ShouldBe(
        [
            typeof(PlainModel).FullName + ": a model that isn't a record",
            typeof(OpenRecordModel).FullName + ": a model that isn't sealed",
            typeof(PlainModelWithAHelper).FullName + ": a model that isn't a record",
        ]);
    }

    private static List<string> Offenders(IEnumerable<Type> types)
        => types.Where(IsModel)
            .Select(type => (type, record: IsRecord(type)))
            .Where(model => !model.record || !IsSealedOrStruct(model.type))
            .Select(model => model.type.FullName + (model.record ? ": a model that isn't sealed" : ": a model that isn't a record"))
            .ToList();

    private static bool IsSealedOrStruct(Type type) => type.IsSealed || type.IsValueType;

    private static bool IsRecord(Type type) => type.GetMethod("PrintMembers", Declared, null, [typeof(System.Text.StringBuilder)], null) is not null;

    private static bool IsModel(Type type)
    {
        if (!HasModelShape(type))
            return false;

        var properties = type.GetProperties(Declared).Where(property => !property.GetMethod!.IsStatic && property.GetMethod.IsPublic).ToList();
        return properties.Count > 0
            && properties.TrueForAll(property => property.SetMethod is null || IsInitOnly(property))
            && !HasOwnMethods(type);
    }

    // A concrete class or struct with no base class of its own (an error type derives from one).
    private static bool HasModelShape(Type type)
        => IsClassOrStruct(type) && (type.BaseType == typeof(object) || type.BaseType == typeof(ValueType));

    private static bool IsClassOrStruct(Type type) => !type.IsAbstract && !type.IsEnum && !type.IsInterface && !IsDelegate(type);

    private static bool IsDelegate(Type type) => typeof(Delegate).IsAssignableFrom(type);

    private static bool IsInitOnly(PropertyInfo property)
        // The compiler recognises System.Runtime.CompilerServices.IsExternalInit by its full name in any assembly, and on net472 each
        // assembly carries its own copy.
        // codeql[cs/class-name-comparison] No single Type to compare with exists, so the full name is the contract.
        => property.SetMethod!.ReturnParameter.GetRequiredCustomModifiers().Any(modifier => modifier.FullName == "System.Runtime.CompilerServices.IsExternalInit");

    // A public method that isn't a property accessor, a constructor, or what a record or an equality override generates (private helpers
    // and compiler-generated members aren't part of the shape).
    private static bool HasOwnMethods(Type type)
    {
        string[] allowed = ["Equals", "GetHashCode", "ToString", "PrintMembers", "Deconstruct", "<Clone>$", "op_Equality", "op_Inequality", "get_EqualityContract"];
        return type.GetMethods(Declared).Any(method => method.IsPublic && !method.IsSpecialName && !allowed.Contains(method.Name));
    }

    // Fixtures: a model written as a plain class, a sealed record, an unsealed record, and what isn't a model. The test reads them
    // by reflection and never creates one.
#pragma warning disable CA1812 // The fixtures are only reflected on
    internal sealed class PlainModel(int value)
    {
        public int Value { get; } = value;
    }

    internal sealed class PlainModelWithAHelper(int value)
    {
        public int Value { get; } = value;

        private int Twice() => Value * 2;

        public override string ToString() => Twice().ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    internal sealed record SealedRecordModel(int Value);

    internal record OpenRecordModel(int Value);

    // Derived only so that CA1852 doesn't ask for OpenRecordModel to be sealed: it is the unsealed record the test needs.
    internal sealed record DerivedRecord(int Value) : OpenRecordModel(Value);

    internal sealed class ClassWithAMethod(int value)
    {
        public int Value { get; } = value;

        public int Twice() => Value * 2;
    }

    internal sealed class OptionsLikeClass
    {
        public int Value { get; set; }
    }

    internal sealed class DerivedClass : BaseClass
    {
        public int Value { get; } = 1;
    }

    internal sealed class WithoutProperties;

    internal class BaseClass;
#pragma warning restore CA1812
}
