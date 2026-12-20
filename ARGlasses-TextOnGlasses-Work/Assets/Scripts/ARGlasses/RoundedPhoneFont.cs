using UnityEngine;

namespace Experiment1.ARGlasses
{
    internal static class RoundedPhoneFont
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        public static void Apply(AndroidJavaObject activity, AndroidJavaObject view)
        {
            try
            {
                using var assets = activity.Call<AndroidJavaObject>("getAssets");
                using var typeface = new AndroidJavaClass("android.graphics.Typeface");
                using var font = typeface.CallStatic<AndroidJavaObject>("createFromAsset", assets,
                    "fonts/MPLUSRounded1c-Medium.ttf");
                view.Call("setTypeface", font);
            }
            catch (System.Exception error)
            {
                Debug.LogWarning("[ARGlasses] Rounded phone font unavailable: " + error.Message);
            }
        }
#endif
    }
}
