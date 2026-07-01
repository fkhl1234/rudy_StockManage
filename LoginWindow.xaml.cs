using System.Windows;
using StockManagerApp.Services;

namespace StockManagerApp;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
    }

    private void LoginButton_Click(object sender, RoutedEventArgs e)
    {
        if (AuthService.Validate(UserBox.Text.Trim(), PasswordBox.Password.Trim()))
        {
            DialogResult = true;
            Close();
            return;
        }

        MessageBox.Show("아이디 또는 비밀번호가 올바르지 않습니다.", "로그인 실패");
    }
}
