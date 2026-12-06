pipeline {
    agent any

    stages {
        stage('Checkout') {
            steps {
                checkout scm
                sh 'git branch --show-current || true'
                sh 'git log -1 --oneline'
            }
        }
    }
}