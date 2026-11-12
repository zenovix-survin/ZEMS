using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.Interfaces
{
    public interface ICelebrationService
    {
        Task<CelebrationPostResponseDto> PublishRecognitionAsync(
      PublishRecognitionDto dto);
        Task<List<CelebrationPostResponseDto>> GetCelebrationPostsAsync(DateOnly? date = null, CelebrationType? type = null);
        Task<List<CelebrationPostResponseDto>> GetTodayWishesAsync();
        Task GenerateDailyCelebrationPostsAsync(DateOnly? targetDate = null);
        Task<List<CelebrationNotificationDto>> GetAdminCelebrationNotificationsAsync(int daysInAdvance = 7, DateOnly? referenceDate = null);
    }
}
