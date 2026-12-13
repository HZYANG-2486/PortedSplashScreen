using PortedSplashScreen.Models;
using PortedSplashScreen.Services;

namespace PortedSplashScreen.Tests;

public sealed class CustomSplashFeatureTests
{
    [Fact]
    public void ComponentRegistry_AllKindsHaveDefaultsAndNames()
    {
        foreach (var descriptor in CustomSplashComponentRegistry.All)
        {
            var element = descriptor.CreateDefault();
            Assert.Equal(descriptor.Kind, CustomSplashComponentRegistry.Get(descriptor.Kind).Kind);
            Assert.False(string.IsNullOrWhiteSpace(descriptor.DisplayName));
            Assert.True(element.Width > 0);
            Assert.True(element.Height > 0);
        }
    }

    [Fact]
    public void Create_UsesDescriptorDefaultsAndPosition()
    {
        var element = CustomSplashComponentRegistry.Create(
            CustomSplashElement.KindProgress, 12.5, 24.5, 3);

        Assert.Equal(CustomSplashElement.KindProgress, element.Kind);
        Assert.Equal(12.5, element.X);
        Assert.Equal(24.5, element.Y);
        Assert.Equal(3, element.Layer);
        Assert.Equal(5, element.CornerRadius);
    }

    [Fact]
    public void FeatureRegistry_EnsureFindRemoveAndReadFallbacks()
    {
        var element = new CustomSplashElement
        {
            Opacity = 0.4,
            Rotation = 25,
            CornerRadius = 6
        };

        Assert.Equal(0.4, CustomSplashFeatureRegistry.GetOpacity(element));
        Assert.Equal(25, CustomSplashFeatureRegistry.GetRotation(element));
        Assert.Equal(6, CustomSplashFeatureRegistry.GetCornerRadius(element));

        var corner = CustomSplashFeatureRegistry.Ensure(element, CustomSplashFeatureKinds.Corner);
        corner.Radius = 10;
        Assert.Equal(10, CustomSplashFeatureRegistry.GetCornerRadius(element));
        Assert.Same(corner, CustomSplashFeatureRegistry.Find(element, " CORNER "));
        Assert.True(CustomSplashFeatureRegistry.Remove(element, CustomSplashFeatureKinds.Corner));
        Assert.False(CustomSplashFeatureRegistry.Remove(element, CustomSplashFeatureKinds.Corner));
    }

    [Fact]
    public void Migration_DerivesFeaturesFromLegacyFields()
    {
        var element = new CustomSplashElement
        {
            Opacity = 0.5,
            Rotation = 30,
            CornerRadius = 8
        };

        CustomSplashStyleMigration.UpgradeElement(element);

        Assert.Equal(0.5, CustomSplashFeatureRegistry.Find(element, CustomSplashFeatureKinds.Opacity)!.Value);
        Assert.Equal(30, CustomSplashFeatureRegistry.Find(element, CustomSplashFeatureKinds.Rotate)!.Angle);
        Assert.Equal(8, CustomSplashFeatureRegistry.Find(element, CustomSplashFeatureKinds.Corner)!.Radius);
    }

    [Fact]
    public void Migration_DoesNotAddFeaturesForDefaultValues()
    {
        var element = new CustomSplashElement();

        CustomSplashStyleMigration.UpgradeElement(element);

        Assert.Empty(element.Features);
    }

    [Fact]
    public void Migration_SyncsLegacyFieldsFromFeatures()
    {
        var element = new CustomSplashElement
        {
            Features =
            [
                new ElementFeature { Kind = CustomSplashFeatureKinds.Opacity, Value = 0.25 },
                new ElementFeature { Kind = CustomSplashFeatureKinds.Rotate, Angle = 45 },
                new ElementFeature { Kind = CustomSplashFeatureKinds.Corner, Radius = 12 }
            ]
        };

        CustomSplashStyleMigration.SyncLegacyFields(element);

        Assert.Equal(0.25, element.Opacity);
        Assert.Equal(45, element.Rotation);
        Assert.Equal(12, element.CornerRadius);
    }

    [Fact]
    public void Migration_NormalizesKindsAndRemovesDuplicates()
    {
        var element = new CustomSplashElement
        {
            Features =
            [
                new ElementFeature { Kind = " CORNER ", Radius = 4 },
                new ElementFeature { Kind = "corner", Radius = 9 },
                new ElementFeature { Kind = "" }
            ]
        };

        CustomSplashStyleMigration.UpgradeElement(element);

        var feature = Assert.Single(element.Features);
        Assert.Equal(CustomSplashFeatureKinds.Corner, feature.Kind);
        Assert.Equal(4, feature.Radius);
    }

    [Fact]
    public void Serializer_WritesV2WithFeaturesAndLegacyFields()
    {
        var style = CreateStyle();
        style.Elements.Add(new CustomSplashElement
        {
            Opacity = 0.5,
            Rotation = 30,
            CornerRadius = 8,
            Features =
            [
                new ElementFeature { Kind = CustomSplashFeatureKinds.Shadow, Blur = 12, Color = "#80000000" }
            ]
        });

        var json = CustomSplashStyleSerializer.Serialize(style);

        Assert.Contains("\"schemaVersion\": 2", json);
        Assert.Contains("\"features\"", json);
        Assert.Contains("\"rotation\": 30", json);
        Assert.Contains("\"opacity\": 0.5", json);
        Assert.Contains("\"cornerRadius\": 8", json);
        Assert.Contains(CustomSplashFeatureKinds.Shadow, json);
    }

    [Fact]
    public void Serializer_ReadsV1AndUpgradesToV2()
    {
        const string json = """
        {
          "schemaVersion": 1,
          "id": "legacy",
          "name": "旧样式",
          "width": 640,
          "height": 400,
          "elements": [
            {
              "kind": "text",
              "x": 10,
              "y": 10,
              "width": 200,
              "height": 40,
              "rotation": 30,
              "opacity": 0.5,
              "cornerRadius": 8,
              "text": "旧文字"
            }
          ]
        }
        """;

        Assert.True(CustomSplashStyleSerializer.TryDeserialize(json, out var style, out var error), error);
        Assert.Equal(CustomSplashStyle.CurrentSchemaVersion, style!.SchemaVersion);
        var element = Assert.Single(style.Elements);
        Assert.Equal(30, CustomSplashFeatureRegistry.Find(element, CustomSplashFeatureKinds.Rotate)!.Angle);
        Assert.Equal(0.5, CustomSplashFeatureRegistry.Find(element, CustomSplashFeatureKinds.Opacity)!.Value);
        Assert.Equal(8, CustomSplashFeatureRegistry.Find(element, CustomSplashFeatureKinds.Corner)!.Radius);
    }

    [Fact]
    public void Serializer_PreservesUnknownFeatureFields()
    {
        const string json = """
        {
          "schemaVersion": 2,
          "id": "future",
          "name": "未来样式",
          "width": 640,
          "height": 400,
          "elements": [
            {
              "kind": "text",
              "x": 0,
              "y": 0,
              "width": 100,
              "height": 20,
              "features": [
                { "kind": "glow", "intensity": 0.8 }
              ]
            }
          ]
        }
        """;

        Assert.True(CustomSplashStyleSerializer.TryDeserialize(json, out var style, out var error), error);
        var feature = Assert.Single(style!.Elements[0].Features);
        Assert.Equal("glow", feature.Kind);
        Assert.True(feature.Extra!.ContainsKey("intensity"));

        var roundTrip = CustomSplashStyleSerializer.Serialize(style);
        Assert.Contains("\"intensity\": 0.8", roundTrip);
    }

    [Theory]
    [InlineData(CustomSplashFeatureKinds.Corner, -1.0, 0.0, 0.0, "")]
    [InlineData(CustomSplashFeatureKinds.Opacity, 0.0, 1.5, 0.0, "")]
    [InlineData(CustomSplashFeatureKinds.Rotate, 0.0, 0.0, 181.0, "#80000000")]
    [InlineData(CustomSplashFeatureKinds.Shadow, 0.0, 0.0, 0.0, "not-a-color")]
    public void Serializer_RejectsInvalidFeatureValues(
        string kind, double radius, double value, double angle, string color)
    {
        var style = CreateStyle();
        style.Elements.Add(new CustomSplashElement
        {
            Features =
            [
                new ElementFeature
                {
                    Kind = kind,
                    Radius = radius,
                    Value = value,
                    Angle = angle,
                    Color = color
                }
            ]
        });

        Assert.NotNull(CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void Serializer_AllowsUnknownFeatureKind()
    {
        var style = CreateStyle();
        style.Elements.Add(new CustomSplashElement
        {
            Features = [new ElementFeature { Kind = "future-glow" }]
        });

        Assert.Null(CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void Serializer_RejectsTooManyFeatures()
    {
        var style = CreateStyle();
        var element = new CustomSplashElement();
        for (var i = 0; i < CustomSplashStyleSerializer.MaxFeatures + 1; i++)
        {
            element.Features.Add(new ElementFeature { Kind = "future-" + i });
        }

        style.Elements.Add(element);

        Assert.NotNull(CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void Serializer_DropsNullFeaturesDuringUpgrade()
    {
        const string json = """
        {
          "schemaVersion": 2,
          "id": "null-feature",
          "name": "空特性",
          "width": 640,
          "height": 400,
          "elements": [
            {
              "kind": "text",
              "x": 0,
              "y": 0,
              "width": 100,
              "height": 20,
              "features": [ null ]
            }
          ]
        }
        """;

        Assert.True(CustomSplashStyleSerializer.TryDeserialize(json, out var style, out var error), error);
        Assert.Empty(style!.Elements[0].Features);
    }

    [Fact]
    public void Serializer_RejectsNullFeatureInMemory()
    {
        var style = CreateStyle();
        var element = new CustomSplashElement();
        element.Features.Add(null!);
        style.Elements.Add(element);

        Assert.NotNull(CustomSplashStyleSerializer.Validate(style));
    }

    [Theory]
    [InlineData(null, "Linear")]
    [InlineData("", "Linear")]
    [InlineData("linear", "Linear")]
    [InlineData("Radial", "Radial")]
    [InlineData("image", "Image")]
    [InlineData("unknown", "Linear")]
    public void NormalizeFeatureMask_HandlesModes(string? mode, string expected)
    {
        Assert.Equal(expected, CustomSplashStyleValues.NormalizeFeatureMask(mode));
    }

    [Fact]
    public void Serializer_AcceptsGradientMaskFeature()
    {
        var style = CreateStyle();
        style.Elements.Add(new CustomSplashElement
        {
            Features =
            [
                new ElementFeature
                {
                    Kind = CustomSplashFeatureKinds.Mask,
                    Mode = "Linear",
                    Color = "#FFFFFFFF",
                    EndColor = "#00000000",
                    Angle = 45,
                    Animate = true
                }
            ]
        });

        Assert.Null(CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void Serializer_RejectsMaskFeatureWithUnknownImage()
    {
        var style = CreateStyle();
        style.Elements.Add(new CustomSplashElement
        {
            Features =
            [
                new ElementFeature
                {
                    Kind = CustomSplashFeatureKinds.Mask,
                    Mode = "Image",
                    ImageKey = "missing.png"
                }
            ]
        });

        Assert.NotNull(CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void ComponentRegistry_PropertiesCanReadDefaults()
    {
        foreach (var descriptor in CustomSplashComponentRegistry.All)
        {
            var element = descriptor.CreateDefault();
            Assert.NotEmpty(descriptor.Properties);
            foreach (var property in descriptor.Properties)
            {
                Assert.False(string.IsNullOrWhiteSpace(property.Label));
                _ = property.Get(element);
            }
        }
    }

    private static CustomSplashStyle CreateStyle() => new()
    {
        SchemaVersion = CustomSplashStyle.CurrentSchemaVersion,
        Id = "feature-test",
        Name = "特性测试"
    };
}
