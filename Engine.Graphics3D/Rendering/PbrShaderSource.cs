using Engine.Graphics.Resources;

namespace Engine.Graphics3D.Rendering;

/// <summary>
/// GLSL 3.30 metallic-roughness PBR shader.
/// Uses the Vertex3D attribute layout and MaterialPbrShaderBindings contract.
/// </summary>
public static class PbrShaderSource
{
    public const string Vertex = """
        #version 330 core

        layout(location = 0) in vec3 aPosition;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec2 aTexCoord;

        uniform mat4 uModel;
        uniform mat4 uView;
        uniform mat4 uProjection;

        out vec3 vWorldPosition;
        out vec3 vWorldNormal;
        out vec3 vViewDirection;
        out vec2 vTexCoord;

        void main()
        {
            vec4 worldPosition =
                uModel * vec4(aPosition, 1.0);

            mat3 normalMatrix =
                transpose(inverse(mat3(uModel)));

            vec3 cameraPosition =
                (inverse(uView) * vec4(0.0, 0.0, 0.0, 1.0)).xyz;

            vWorldPosition = worldPosition.xyz;
            vWorldNormal = normalize(normalMatrix * aNormal);
            vViewDirection = cameraPosition - worldPosition.xyz;
            vTexCoord = aTexCoord;

            gl_Position =
                uProjection *
                uView *
                worldPosition;
        }
        """;

    public const string Fragment = """
        #version 330 core

        const float PI = 3.14159265359;
        const int MAX_POINT_LIGHTS = 4;

        struct PointLightData
        {
            vec3 position;
            vec3 color;
            float intensity;
            float range;
        };

        uniform vec3 uBaseColorFactor;
        uniform float uBaseColorAlpha;
        uniform float uMetallicFactor;
        uniform float uRoughnessFactor;
        uniform vec3 uEmissiveFactor;

        uniform int uAlphaMode;
        uniform float uAlphaCutoff;
        uniform int uDoubleSided;
        uniform float uNormalScale;
        uniform float uOcclusionStrength;

        uniform int uHasBaseColorTexture;
        uniform int uHasMetallicRoughnessTexture;
        uniform int uHasNormalTexture;
        uniform int uHasOcclusionTexture;
        uniform int uHasEmissiveTexture;

        uniform sampler2D uBaseColorTexture;
        uniform sampler2D uMetallicRoughnessTexture;
        uniform sampler2D uNormalTexture;
        uniform sampler2D uOcclusionTexture;
        uniform sampler2D uEmissiveTexture;

        uniform vec3 uDirectionalLightDirection;
        uniform vec3 uDirectionalLightColor;
        uniform float uDirectionalLightIntensity;

        uniform PointLightData uPointLights[MAX_POINT_LIGHTS];

        in vec3 vWorldPosition;
        in vec3 vWorldNormal;
        in vec3 vViewDirection;
        in vec2 vTexCoord;

        out vec4 FragColor;

        float DistributionGGX(
            vec3 normal,
            vec3 halfway,
            float roughness)
        {
            float alpha = roughness * roughness;
            float alphaSquared = alpha * alpha;

            float normalHalfway =
                max(dot(normal, halfway), 0.0);

            float denominator =
                normalHalfway * normalHalfway *
                (alphaSquared - 1.0) + 1.0;

            return alphaSquared /
                max(PI * denominator * denominator, 0.000001);
        }

        float GeometrySchlickGGX(
            float normalDirection,
            float roughness)
        {
            float r = roughness + 1.0;
            float k = (r * r) / 8.0;

            return normalDirection /
                max(normalDirection * (1.0 - k) + k, 0.000001);
        }

        float GeometrySmith(
            vec3 normal,
            vec3 viewDirection,
            vec3 lightDirection,
            float roughness)
        {
            float normalView =
                max(dot(normal, viewDirection), 0.0);

            float normalLight =
                max(dot(normal, lightDirection), 0.0);

            return
                GeometrySchlickGGX(normalView, roughness) *
                GeometrySchlickGGX(normalLight, roughness);
        }

        vec3 FresnelSchlick(
            float cosine,
            vec3 reflectance)
        {
            return reflectance +
                (1.0 - reflectance) *
                pow(clamp(1.0 - cosine, 0.0, 1.0), 5.0);
        }

        vec3 CalculateDirectLighting(
            vec3 normal,
            vec3 viewDirection,
            vec3 lightDirection,
            vec3 radiance,
            vec3 albedo,
            float metallic,
            float roughness)
        {
            vec3 halfway =
                normalize(viewDirection + lightDirection);

            float normalLight =
                max(dot(normal, lightDirection), 0.0);

            float normalView =
                max(dot(normal, viewDirection), 0.0);

            if (normalLight <= 0.0 || normalView <= 0.0)
                return vec3(0.0);

            vec3 reflectance =
                mix(vec3(0.04), albedo, metallic);

            float distribution =
                DistributionGGX(normal, halfway, roughness);

            float geometry =
                GeometrySmith(
                    normal,
                    viewDirection,
                    lightDirection,
                    roughness);

            vec3 fresnel =
                FresnelSchlick(
                    max(dot(halfway, viewDirection), 0.0),
                    reflectance);

            vec3 numerator =
                distribution * geometry * fresnel;

            float denominator =
                4.0 * normalView * normalLight + 0.0001;

            vec3 specular = numerator / denominator;

            vec3 diffuseWeight =
                (1.0 - fresnel) * (1.0 - metallic);

            vec3 diffuse =
                diffuseWeight * albedo / PI;

            return
                (diffuse + specular) *
                radiance *
                normalLight;
        }

        vec3 CalculateMappedNormal(vec3 normal)
        {
            vec3 tangentNormal =
                texture(uNormalTexture, vTexCoord).xyz * 2.0 - 1.0;

            tangentNormal.xy *= uNormalScale;

            // Derive the tangent frame from position and UV derivatives.
            // Vertex3D currently has no tangent attribute.
            vec3 positionDx = dFdx(vWorldPosition);
            vec3 positionDy = dFdy(vWorldPosition);

            vec2 uvDx = dFdx(vTexCoord);
            vec2 uvDy = dFdy(vTexCoord);

            float determinant =
                uvDx.x * uvDy.y - uvDx.y * uvDy.x;

            if (abs(determinant) < 0.000001)
                return normal;

            vec3 tangent = normalize(
                (positionDx * uvDy.y - positionDy * uvDx.y) /
                determinant);

            vec3 bitangent = normalize(
                (-positionDx * uvDy.x + positionDy * uvDx.x) /
                determinant);

            return normalize(
                mat3(tangent, bitangent, normal) * tangentNormal);
        }

        void main()
        {
            vec4 baseColor = vec4(
                uBaseColorFactor,
                uBaseColorAlpha);

            if (uHasBaseColorTexture != 0)
            {
                baseColor *= texture(
                    uBaseColorTexture,
                    vTexCoord);
            }

            // Alpha mode: 0 = Opaque, 1 = Mask, 2 = Blend.
            if (uAlphaMode == 1 &&
                baseColor.a < uAlphaCutoff)
            {
                discard;
            }

            float metallic = uMetallicFactor;
            float roughness = uRoughnessFactor;

            if (uHasMetallicRoughnessTexture != 0)
            {
                vec4 materialSample = texture(
                    uMetallicRoughnessTexture,
                    vTexCoord);

                // glTF metallic-roughness convention:
                // Green = roughness, Blue = metallic.
                roughness *= materialSample.g;
                metallic *= materialSample.b;
            }

            metallic = clamp(metallic, 0.0, 1.0);
            roughness = clamp(roughness, 0.04, 1.0);

            vec3 normal = normalize(vWorldNormal);

            if (uDoubleSided != 0 && !gl_FrontFacing)
                normal = -normal;

            if (uHasNormalTexture != 0)
                normal = CalculateMappedNormal(normal);

            vec3 viewDirection =
                normalize(vViewDirection);

            float ambientOcclusion = 1.0;

            if (uHasOcclusionTexture != 0)
            {
                float occlusionSample = texture(
                    uOcclusionTexture,
                    vTexCoord).r;

                ambientOcclusion = mix(
                    1.0,
                    occlusionSample,
                    uOcclusionStrength);
            }

            vec3 directLighting = vec3(0.0);

            // Directional light.
            vec3 directionalDirection =
                normalize(uDirectionalLightDirection);

            directLighting += CalculateDirectLighting(
                normal,
                viewDirection,
                directionalDirection,
                uDirectionalLightColor *
                    uDirectionalLightIntensity,
                baseColor.rgb,
                metallic,
                roughness);

            // Point lights.
            for (int i = 0; i < MAX_POINT_LIGHTS; i++)
            {
                PointLightData light = uPointLights[i];

                if (light.intensity <= 0.0)
                    continue;

                vec3 toLight =
                    light.position - vWorldPosition;

                float distanceToLight = length(toLight);

                if (distanceToLight >= light.range ||
                    distanceToLight <= 0.0001)
                {
                    continue;
                }

                vec3 lightDirection =
                    toLight / distanceToLight;

                float rangeFactor = clamp(
                    1.0 - distanceToLight / light.range,
                    0.0,
                    1.0);

                float attenuation =
                    rangeFactor * rangeFactor /
                    max(distanceToLight * distanceToLight, 0.01);

                directLighting += CalculateDirectLighting(
                    normal,
                    viewDirection,
                    lightDirection,
                    light.color * light.intensity * attenuation,
                    baseColor.rgb,
                    metallic,
                    roughness);
            }

            // Simple ambient term. Environment lighting and IBL
            // will be introduced as a separate rendering capability.
            vec3 ambientLighting =
                vec3(0.03) *
                baseColor.rgb *
                ambientOcclusion;

            vec3 emissive = uEmissiveFactor;

            if (uHasEmissiveTexture != 0)
            {
                emissive *= texture(
                    uEmissiveTexture,
                    vTexCoord).rgb;
            }

            vec3 color =
                ambientLighting +
                directLighting +
                emissive;

            float outputAlpha =
                uAlphaMode == 0 ? 1.0 : baseColor.a;

            FragColor = vec4(color, outputAlpha);
        }
        """;

    public static ShaderDescription CreateDescription()
    {
        return new ShaderDescription(Vertex, Fragment);
    }
}