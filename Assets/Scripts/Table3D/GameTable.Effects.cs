using UnityEngine;

namespace Commander.Table3D
{
    // The third dimension of the table: cards that are lifted, and the light and sparks around what happens.
    public sealed partial class GameTable
    {
        private EffectLayer _effects;

        private bool HasEffects => _local.ShowsEffects && _local.AnimationSpeed > 0 && _effects.IsAvailable;

        private void StartEffects() => _effects.Clear();

        /// <summary>Starts what belongs to the last events. The table must already have its new layout.</summary>
        private void ShowEffects()
        {
            var effects = _motion.TakeEffects();
            if (!HasEffects) return;
            foreach (var effect in effects) _effects.Play(effect);
        }

        private void TickEffects(float seconds)
        {
            _arrowObjects.Tick(seconds * Mathf.Max(1, _motion.Speed));
            var before = _effects.Shake;
            _effects.Tick(seconds * _motion.Speed, Time.unscaledDeltaTime, 1f / _local.FrameRate);
            if (_effects.Shake != before) PlaceCamera();
        }

        /// <summary>
        /// Where a card seems to be that is held over the table. It is closer to the camera, so it looks larger, and farther
        /// from the middle of the screen.
        /// </summary>
        private CardPose Project(CardPose pose, CardLift lift)
        {
            if (lift.IsFlat) return pose;
            var share = CameraHeight / (CameraHeight - lift.Height);
            var middle = FindCameraPlace();
            return new CardPose(middle.x + (pose.X + lift.X - middle.x) * share, middle.y + (pose.Z + lift.Z - middle.y) * share, pose.Scale * share, pose.Turn);
        }

        /// <summary>The place on the table that the camera looks at, with Y towards the top of the screen.</summary>
        private Vector2 FindCameraPlace() => new Vector2(_view.X, _view.Z) + GetScreenMiddle() / (_pixelsPerUnit * _view.Zoom) + _effects.Shake;
    }
}
