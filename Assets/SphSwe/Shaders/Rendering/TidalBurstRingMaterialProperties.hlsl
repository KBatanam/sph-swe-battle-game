#ifndef TIDAL_BURST_RING_MATERIAL_PROPERTIES_INCLUDED
#define TIDAL_BURST_RING_MATERIAL_PROPERTIES_INCLUDED

CBUFFER_START(UnityPerMaterial)
    half4 _RingColor;
    float _ExpansionProgress;
    float _RingHalfWidth;
    float _EdgeSoftness;
    float _Intensity;
CBUFFER_END

#endif