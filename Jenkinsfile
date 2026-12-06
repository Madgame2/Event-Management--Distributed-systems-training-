pipeline {
    agent any

    stages {
        stage('Checkout') {
            steps {
                checkout scm
                sh 'git log -1 --oneline'
            }
        }
        
        stage('Restore') {
            steps {
                sh 'dotnet restore Server/Server.csproj'
                sh 'dotnet restore Tests/Tests.csproj'
                }
            }
            
        stage('Build') {
            steps {
                sh 'dotnet build Server/Server.csproj --configuration Release --no-restore'
            }
       }
    }
}