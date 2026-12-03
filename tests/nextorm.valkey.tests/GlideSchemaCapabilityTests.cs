using FluentAssertions;
using Valkey.Glide;
using Xunit;

namespace NextORM.Valkey.Tests;

public sealed class GlideSchemaCapabilityTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(10201, false)]
    [InlineData(10300, true)]
    public void RejectsAbsentOrOutdatedRequiredModules(long searchVersion, bool json)
    {
        object?[] modules = searchVersion == 0 ? [] :
            [new object?[] { new GlideString("name"), new GlideString("search"), new GlideString("ver"), searchVersion }];
        var schema = new ValkeyIndexSchema("required-capabilities",
            json ? ValkeyStorageKind.Json : ValkeyStorageKind.Hash, new Dictionary<string, ValkeySchemaField>());

        var validate = () => GlideSchema.CheckModules(modules, schema);

        validate.Should().Throw<NotSupportedException>()
            .WithMessage("*required-capabilities*requires Search 1.3.0 or newer*JSON module for JSON mappings*");
    }
}
