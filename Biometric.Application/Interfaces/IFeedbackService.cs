using BiometricSystem.Biometric.Application.DTOs;

namespace BiometricSystem.Biometric.Application.Interfaces
{
    public interface IFeedbackService
    {
        Task<FeedbackResponse> SubmitAsync(
            int employeeId,
            SubmitFeedbackDto dto);

        Task<List<FeedbackResponse>> GetAllAsync();

        Task<bool> UpdateStatusAsync(
            int id,
            UpdateFeedback dto);

        Task<bool> DeleteAsync(int id);
    }
}
