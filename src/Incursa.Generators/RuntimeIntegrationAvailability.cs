namespace Incursa.Generators;

using System;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;

[StructLayout(LayoutKind.Auto)]
internal readonly struct RuntimeIntegrationAvailability : IEquatable<RuntimeIntegrationAvailability>
{
    public RuntimeIntegrationAvailability(bool entityFramework, bool fastId, bool fluentValidation)
    {
        EntityFramework = entityFramework;
        FastId = fastId;
        FluentValidation = fluentValidation;
    }

    public bool EntityFramework { get; }

    public bool FastId { get; }

    public bool FluentValidation { get; }

    public static RuntimeIntegrationAvailability From(Compilation compilation) => new(
        compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter`2") is not null,
        compilation.GetTypeByMetadataName("Incursa.FastId") is not null,
        compilation.GetTypeByMetadataName("FluentValidation.AbstractValidator`1") is not null);

    public bool Equals(RuntimeIntegrationAvailability other) =>
        EntityFramework == other.EntityFramework
        && FastId == other.FastId
        && FluentValidation == other.FluentValidation;

    public override bool Equals(object? obj) => obj is RuntimeIntegrationAvailability other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var hashCode = EntityFramework.GetHashCode();
            hashCode = (hashCode * 397) ^ FastId.GetHashCode();
            hashCode = (hashCode * 397) ^ FluentValidation.GetHashCode();
            return hashCode;
        }
    }
}
