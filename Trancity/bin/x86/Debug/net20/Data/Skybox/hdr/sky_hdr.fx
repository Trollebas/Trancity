// Sky HDR — HDR-подобная обработка только для скайбокса.
// Не требует ReShade и доступа к BackBuffer.

float4x4 worldViewProjection;
bool hasTexture;
float intencity;
float4 ambient_color;

// Настройки эффекта — крутятся прямо в шейдере.
static const float Exposure     = 1.35;   // общая яркость
static const float Contrast     = 1.15;   // контраст
static const float Saturation   = 1.20;   // насыщенность
static const float HighlightSoft = 0.95;  // мягкое "загибание" ярких зон
static const float GlowStrength = 0.35;   // светящийся край диска

texture texture0;
sampler2D texSampler0 : TEXUNIT0 = sampler_state
{
    Texture = (texture0);
    MIPFILTER = LINEAR;
    MAGFILTER = LINEAR;
    MINFILTER = LINEAR;
};

struct a2v { float4 position : POSITION0; float2 texCoord : TEXCOORD0; };
struct v2p { float4 position : POSITION0; float2 texCoord : TEXCOORD0; };
struct p2f { float4 color : COLOR0; };

void VShader(in a2v IN, out v2p OUT)
{
    OUT.position = mul(IN.position, worldViewProjection);
    OUT.texCoord = IN.texCoord;
}

// HDR-подобная кривая без чтения соседних пикселей.
float3 HDR_Curve(float3 c)
{
    // 1. Экспозиция + глобальная интенсивность сцены.
    c *= Exposure * intencity;

    // 2. Мягкий highlight rolloff — яркие зоны «упираются» в потолок.
    c = c / (c + HighlightSoft);

    // 3. Контраст вокруг среднего серого (0.5).
    c = saturate((c - 0.5) * Contrast + 0.5);

    // 4. Насыщенность.
    float lum = dot(c, float3(0.299, 0.587, 0.114));
    c = lerp(lum.xxx, c, Saturation);

    // 5. Лёгкое «свечение» ярких участков — boost для пикселей > 0.6.
    float glow = saturate((lum - 0.6) / 0.4);
    c += glow * GlowStrength;

    return saturate(c);
}

void PShader(in v2p IN, out p2f OUT)
{
    float4 c = tex2D(texSampler0, IN.texCoord);
    float3 hdr = HDR_Curve(c.rgb);
    OUT.color = float4(hdr, 1.0);
}

technique simple_skybox
{
    pass p0
    {
        LIGHTING = FALSE;
        ZENABLE = FALSE;
        ZWRITEENABLE = FALSE;
        ALPHATESTENABLE = FALSE;
        ALPHABLENDENABLE = FALSE;
        CULLMODE = CCW;

        vertexshader = compile vs_2_0 VShader();
        pixelshader = compile ps_2_0 PShader();
    }
}