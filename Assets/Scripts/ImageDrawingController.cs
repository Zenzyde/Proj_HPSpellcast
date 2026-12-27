
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class ImageDrawingController : MonoBehaviour
{
    [SerializeField] private Transform drawingPanel;
    [SerializeField] private RawImage drawingTexture;
    [SerializeField] private InputField drawingName;

    private Color drawColor = Color.black;
    private int brushSize = 4;

    private bool isDrawing = false;
    private bool isPointerDrawing = false;

    private WandController wandController;
    private Texture2D drawingTexture2D;
    private Color32[] pixels;

    private Vector2 lastDrawPosition;

    private RectTransform drawingRect;

    private const int TextureWidth = 512;
    private const int TextureHeight = 512;

    void Start()
    {
        wandController = FindAnyObjectByType<WandController>();

        drawingPanel.gameObject.SetActive(false);

        drawingRect = drawingTexture.rectTransform;

        InitializeTexture();
    }

    private void InitializeTexture()
    {
        drawingTexture2D = new Texture2D(
            TextureWidth,
            TextureHeight,
            TextureFormat.RGBA32,
            false
        );

        drawingTexture2D.filterMode = FilterMode.Bilinear;
        drawingTexture2D.wrapMode = TextureWrapMode.Clamp;

        pixels = new Color32[TextureWidth * TextureHeight];

        drawingTexture.texture = drawingTexture2D;

        ClearDrawing();
    }

    void Update()
    {
        if (!isDrawing || Mouse.current == null)
            return;

        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            if (TryGetTexturePosition(out Vector2 position))
            {
                isPointerDrawing = true;
                lastDrawPosition = position;

                DrawBrush(position);
                ApplyChanges();
            }
        }

        if (Mouse.current.leftButton.isPressed && isPointerDrawing)
        {
            if (TryGetTexturePosition(out Vector2 position))
            {
                DrawLine(lastDrawPosition, position);

                lastDrawPosition = position;

                ApplyChanges();
            }
            else
            {
                // Stop drawing while outside the RawImage.
                isPointerDrawing = false;
            }
        }

        if (Mouse.current.leftButton.wasReleasedThisFrame)
        {
            isPointerDrawing = false;
        }
    }

    private bool TryGetTexturePosition(out Vector2 texturePosition)
    {
        texturePosition = Vector2.zero;

        Canvas canvas = drawingTexture.canvas;

        Camera eventCamera = null;

        if (canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            eventCamera = canvas.worldCamera;

        Vector2 mousePosition = Mouse.current.position.ReadValue();

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            drawingRect,
            mousePosition,
            eventCamera,
            out Vector2 localPosition))
        {
            return false;
        }

        Rect rect = drawingRect.rect;

        if (!rect.Contains(localPosition))
            return false;

        float normalizedX = (localPosition.x - rect.xMin) / rect.width;
        float normalizedY = (localPosition.y - rect.yMin) / rect.height;

        texturePosition = new Vector2(
            normalizedX * (TextureWidth - 1),
            normalizedY * (TextureHeight - 1)
        );

        return true;
    }

    private void DrawLine(Vector2 from, Vector2 to)
    {
        float distance = Vector2.Distance(from, to);

        int steps = Mathf.CeilToInt(distance);

        for (int i = 0; i <= steps; i++)
        {
            float t = steps == 0 ? 0 : (float)i / steps;

            Vector2 position = Vector2.Lerp(from, to, t);

            DrawBrush(position);
        }
    }

    private void DrawBrush(Vector2 position)
    {
        int centerX = Mathf.RoundToInt(position.x);
        int centerY = Mathf.RoundToInt(position.y);

        for (int x = -brushSize; x <= brushSize; x++)
        {
            for (int y = -brushSize; y <= brushSize; y++)
            {
                int px = centerX + x;
                int py = centerY + y;

                if (px < 0 || px >= TextureWidth ||
                    py < 0 || py >= TextureHeight)
                    continue;

                pixels[py * TextureWidth + px] = drawColor;
            }
        }
    }

    private void ApplyChanges()
    {
        drawingTexture2D.SetPixels32(pixels);
        drawingTexture2D.Apply(false);
    }

    public void ClearDrawing()
    {
        System.Array.Clear(pixels, 0, pixels.Length);
        drawingName.text = "";

        if (drawingTexture2D != null)
            ApplyChanges();
    }

    void OnDestroy()
    {
        if (drawingTexture2D != null)
            Destroy(drawingTexture2D);
    }

    public void ToggleDrawingMode()
    {
        isDrawing = !isDrawing;
        isPointerDrawing = false;

        drawingPanel.gameObject.SetActive(isDrawing);

        ClearDrawing();
    }

    public void SaveDrawing()
    {
        if (string.IsNullOrEmpty(drawingName.text))
            return;

        byte[] bytes = drawingTexture2D.EncodeToPNG();

        wandController.AddSpellPattern(bytes, drawingName.text);

        ClearDrawing();
    }
}
